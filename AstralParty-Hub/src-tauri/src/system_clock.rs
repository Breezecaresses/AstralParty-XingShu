//! 加速模组的“系统组件”：放在游戏程序旁边的 version.dll，源码在 tools/system_clock，由 build.rs 编好带在启动器里。
//! 它只把游戏看到的时间调快，游戏里的插件不开口就什么都不做。同名文件也可能是别的工具放的，玩家没有点头就不动它。
use std::{fs, path::{Path, PathBuf}, time::Duration};

use serde::Serialize;
use sha2::{Digest, Sha256};

use crate::{
    desktop_host::State,
    domain::{error::{HubError, HubResult}, installation::GameInstallation},
    extension_center::{self, ExtensionCenter},
    external_mods::COORDINATED_SPEED,
    game_speed, launcher, mod_resources,
};

const COMPONENT: &[u8] = include_bytes!(concat!(env!("OUT_DIR"), "/system_clock/version.dll"));
pub(crate) const FILE: &str = "version.dll";
const BACKUP: &str = "version.dll.xingshu-backup";
/// 每一版组件里都有这几个字，后面是第几版。
const MARK: &[u8] = b"XINGSHU-SYSTEM-CLOCK/";
/// 组件本身不到 1 MB，更大的不用读。
const MAX_BYTES: u64 = 8 * 1024 * 1024;

#[derive(Debug, Clone, Copy, PartialEq)]
enum Found {
    Nothing,
    /// 星枢的组件。早先测试用的那一个算第 0 版。
    Ours(u32),
    Other,
}

#[derive(Debug, Clone, PartialEq, Serialize)]
pub struct Component {
    /// none、ready、old、other
    state: &'static str,
    running: bool,
    /// 当初让开的别人的文件还留着，移除组件时放回。
    kept: bool,
}

fn err(code: &str, message: impl Into<String>) -> HubError {
    HubError::new(code, message, "SPEED_COMPONENT").with_recoverable(true)
}

fn revision(raw: &[u8]) -> Option<u32> {
    let at = raw.windows(MARK.len()).position(|part| part == MARK)? + MARK.len();
    let digits: Vec<u8> = raw[at..].iter().copied().take(6).take_while(u8::is_ascii_digit).collect();
    std::str::from_utf8(&digits).ok()?.parse().ok()
}

fn found(path: &Path) -> HubResult<Found> {
    let unread = |e: std::io::Error| err("FILE_READ_ERROR", format!("无法读取游戏文件夹里的 {FILE}：{e}"));
    match fs::symlink_metadata(path) {
        Err(e) if e.kind() == std::io::ErrorKind::NotFound => return Ok(Found::Nothing),
        Err(e) => return Err(unread(e)),
        Ok(about) if !about.is_file() || about.len() > MAX_BYTES => return Ok(Found::Other),
        Ok(_) => {}
    }
    let raw = fs::read(path).map_err(unread)?;
    Ok(match revision(&raw) {
        Some(number) => Found::Ours(number),
        None if hex::encode(Sha256::digest(&raw)) == COORDINATED_SPEED => Found::Ours(0),
        None => Found::Other,
    })
}

/// 这个文件是不是星枢自己的组件。读不出来就当作不是。
pub(crate) fn is_ours(path: &Path) -> bool {
    matches!(found(path), Ok(Found::Ours(_)))
}

fn state_of(root: &Path) -> HubResult<&'static str> {
    Ok(match found(&game_speed::path_in(root, FILE)?)? {
        Found::Nothing => "none",
        Found::Ours(number) if number >= revision(COMPONENT).unwrap_or(u32::MAX) => "ready",
        Found::Ours(_) => "old",
        Found::Other => "other",
    })
}

fn component(root: &Path, running: bool) -> HubResult<Component> {
    Ok(Component { state: state_of(root)?, running, kept: game_speed::path_in(root, BACKUP)?.exists() })
}

/// 组件是 64 位的，32 位的程序载入它会直接打不开。
fn is_64_bit(executable: &Path) -> bool {
    use std::io::{Read, Seek, SeekFrom};
    let read = || -> std::io::Result<[u8; 6]> {
        let mut file = fs::File::open(executable)?;
        let (mut at, mut head) = ([0; 4], [0; 6]);
        file.seek(SeekFrom::Start(0x3c))?;
        file.read_exact(&mut at)?;
        file.seek(SeekFrom::Start(u32::from_le_bytes(at).into()))?;
        file.read_exact(&mut head)?;
        Ok(head)
    };
    read().is_ok_and(|head| head == *b"PE\0\0\x64\x86")
}

/// 上一次的备份也不盖掉。
fn free_backup(root: &Path) -> HubResult<PathBuf> {
    let first = game_speed::path_in(root, BACKUP)?;
    if !first.exists() {
        return Ok(first);
    }
    for number in 1..100 {
        let next = game_speed::path_in(root, &format!("{BACKUP}.{number}"))?;
        if !next.exists() {
            // 放回原处时认的是没有编号的那一份，所以它总是最近一次的。
            fs::rename(&first, next).map_err(unmoved)?;
            return Ok(first);
        }
    }
    Err(err("SPEED_COMPONENT_BACKUPS", format!("游戏文件夹里的 {BACKUP} 备份太多了，请先整理。")))
}

fn unmoved(e: std::io::Error) -> HubError {
    err("SPEED_COMPONENT_WRITE", format!("无法改动游戏文件夹里的 {FILE}：{e}"))
}

fn put(root: &Path, replace: bool, settle: Duration) -> HubResult<()> {
    let path = game_speed::path_in(root, FILE)?;
    let unwritten = |e: HubError| err("SPEED_COMPONENT_WRITE", format!("无法写入游戏文件夹：{}", e.message));
    let mut aside = None;
    match found(&path)? {
        Found::Nothing => mod_resources::atomic_create(&path, COMPONENT).map_err(unwritten)?,
        Found::Ours(_) => mod_resources::atomic_write(&path, COMPONENT).map_err(unwritten)?,
        Found::Other if !replace => {
            return Err(err("SPEED_COMPONENT_TAKEN", format!("游戏文件夹里已经有别的工具放的 {FILE}，没有改动它。")));
        }
        Found::Other => {
            let backup = free_backup(root)?;
            fs::rename(&path, &backup).map_err(unmoved)?;
            if let Err(e) = mod_resources::atomic_create(&path, COMPONENT) {
                let _ = fs::rename(&backup, &path);
                return Err(unwritten(e));
            }
            aside = Some(backup);
        }
    }
    // Antivirus software takes a file away a moment after it was written.
    std::thread::sleep(settle);
    if fs::read(&path).is_ok_and(|raw| raw == COMPONENT) {
        return Ok(());
    }
    let mut message = "系统组件写入后被移走或改动了，可能是杀毒软件拦下的。请在杀毒软件里允许它，然后重试。".to_string();
    if let Some(backup) = aside {
        // What cannot be read any more is what we wrote a moment ago.
        if !matches!(found(&path), Ok(Found::Other)) {
            let _ = fs::remove_file(&path);
        }
        if path.exists() || fs::rename(&backup, &path).is_err() {
            message += &format!("原来的 {FILE} 还没有放回去，它在游戏文件夹里，名字是 {BACKUP}。");
        }
    }
    Err(err("SPEED_COMPONENT_GONE", message))
}

/// 只拿走星枢自己的组件，当初让开的文件放回原处。组件已经不在了也放回。返回有没有改动。
pub(crate) fn take_away(root: &Path) -> HubResult<bool> {
    let path = game_speed::path_in(root, FILE)?;
    let backup = game_speed::path_in(root, BACKUP)?;
    match found(&path)? {
        Found::Ours(_) => fs::remove_file(&path).map_err(unmoved)?,
        Found::Nothing if backup.exists() => {}
        _ => return Ok(false),
    }
    if backup.exists() {
        fs::rename(backup, &path).map_err(|e| err("SPEED_COMPONENT_BACKUP", format!("系统组件已移除，但原来的 {FILE} 没能放回去：{e}")))?;
    }
    Ok(true)
}

/// 当 PC 端默认或已选择“系统组件”且游戏未运行时，静默安装内置 rev 1 `version.dll`（并把旧版 rev 0 升级到新版）。
/// 绝不覆盖第三方未知 `version.dll`（`Found::Other`），绝不覆盖用户明确选好的 `engine=game`，也不阻塞安装/启动流程。
pub(crate) fn ensure_default_installed(root: &Path, exe: &Path, running: bool) -> bool {
    ensure_default_installed_with_settle(root, exe, running, Duration::from_millis(200))
}

fn ensure_default_installed_with_settle(root: &Path, exe: &Path, running: bool, settle: Duration) -> bool {
    if running || !game_speed::prefers_system(root) || !is_64_bit(exe) {
        return false;
    }
    let path = match game_speed::path_in(root, FILE) {
        Ok(path) => path,
        Err(e) => {
            tracing::warn!(code = %e.code, "Skipped auto-installing speed system component: {}", e.message);
            return false;
        }
    };
    let latest = revision(COMPONENT).unwrap_or(u32::MAX);
    match found(&path) {
        Ok(Found::Ours(rev)) if rev >= latest => false,
        Ok(Found::Nothing) | Ok(Found::Ours(_)) => match put(root, false, settle) {
            Ok(()) => {
                tracing::info!("Installed/upgraded built-in speed system component (version.dll) at {}", root.display());
                true
            }
            Err(e) => {
                tracing::warn!(code = %e.code, "Auto-install of speed system component skipped (game will fall back to managed): {}", e.message);
                false
            }
        },
        Ok(Found::Other) => {
            tracing::info!("Skipped auto-installing speed system component: third-party version.dll is present at {}", root.display());
            false
        }
        Err(e) => {
            tracing::warn!(code = %e.code, "Skipped auto-installing speed system component: {}", e.message);
            false
        }
    }
}

/// 诊断包里的一句。
pub(crate) fn summary(root: &Path) -> &'static str {
    match state_of(root) {
        Ok("none") => "没有安装",
        Ok("ready") => "已安装",
        Ok("old") => "已安装，不是最新的一版",
        Ok(_) => "同名文件是别的工具放的",
        Err(_) => "没有查成",
    }
}

fn change(game: &GameInstallation, install: bool, replace: bool) -> HubResult<Component> {
    let root = extension_center::game_root(game)?;
    if launcher::is_game_running(game) {
        return Err(err("GAME_RUNNING", "游戏正在运行，请退出游戏后再试。"));
    }
    if install {
        if !game.executable_path.as_deref().is_some_and(|exe| is_64_bit(Path::new(exe))) {
            return Err(err("SPEED_COMPONENT_PLATFORM", "这个游戏程序不是 64 位的，不能使用系统组件。请使用“游戏内”加速。"));
        }
        put(&root, replace, Duration::from_millis(400))?;
    } else {
        take_away(&root)?;
    }
    game_speed::choose_engine(&root, install)?;
    component(&root, false)
}

async fn at_game<T: Send + 'static>(
    installation_id: &str,
    center: &ExtensionCenter,
    work: impl FnOnce(&GameInstallation) -> HubResult<T> + Send + 'static,
) -> HubResult<T> {
    let game = extension_center::get_game(&center.db, installation_id)?;
    tauri::async_runtime::spawn_blocking(move || work(&game))
        .await
        .map_err(|_| err("SPEED_COMPONENT_UNFINISHED", "系统组件未处理完成，请重试。"))?
}

#[tauri::command]
pub async fn launcher_get_speed_component(installation_id: String, center: State<'_, ExtensionCenter>) -> HubResult<Component> {
    at_game(&installation_id, &center, |game| {
        component(&extension_center::game_root(game)?, launcher::is_game_running(game))
    }).await
}

/// 装上后加速方式换成“系统组件”，拿走后换回“游戏内”。
#[tauri::command]
pub async fn launcher_change_speed_component(
    installation_id: String,
    install: bool,
    replace: bool,
    center: State<'_, ExtensionCenter>,
) -> HubResult<Component> {
    let _guard = launcher::INSTALLATION_CHANGE.lock().await;
    at_game(&installation_id, &center, move |game| change(game, install, replace)).await
}

#[cfg(test)]
mod tests {
    use super::*;

    const NOW: Duration = Duration::ZERO;
    fn names(root: &Path) -> Vec<String> {
        let mut all: Vec<_> = fs::read_dir(root).unwrap().map(|e| e.unwrap().file_name().into_string().unwrap()).collect();
        all.sort();
        all
    }

    #[test]
    fn the_component_is_a_64_bit_library_that_says_what_it_is() {
        assert!(revision(COMPONENT).is_some_and(|number| number >= 1));
        let game = tempfile::tempdir().unwrap();
        let path = game.path().join(FILE);
        fs::write(&path, COMPONENT).unwrap();
        assert!(is_64_bit(&path) && is_ours(&path));
        for (raw, right) in [(&b"MZ"[..], false), (&[0; 0x40], false), (&[0xff; 0x40], false)] {
            fs::write(&path, raw).unwrap();
            assert_eq!(is_64_bit(&path), right);
        }
        assert!(!is_64_bit(&game.path().join("missing.exe")));
    }

    #[test]
    fn it_comes_and_goes_without_a_trace() {
        let game = tempfile::tempdir().unwrap();
        let root = game.path();
        assert_eq!(state_of(root).unwrap(), "none");
        assert!(!take_away(root).unwrap());
        put(root, false, NOW).unwrap();
        assert_eq!((state_of(root).unwrap(), names(root)), ("ready", vec![FILE.to_string()]));
        put(root, false, NOW).unwrap();
        assert!(take_away(root).unwrap());
        assert!(names(root).is_empty());
    }

    #[test]
    fn an_older_one_is_replaced_and_a_newer_one_counts_as_ready() {
        let game = tempfile::tempdir().unwrap();
        let path = game.path().join(FILE);
        for (text, state) in [("..XINGSHU-SYSTEM-CLOCK/0\n", "old"), ("XINGSHU-SYSTEM-CLOCK/999\n", "ready"), ("XINGSHU-SYSTEM-CLOCK/\n", "other"), ("XINGSHU-SYSTEM-CLOC", "other"), ("", "other")] {
            fs::write(&path, text).unwrap();
            assert_eq!(state_of(game.path()).unwrap(), state, "{text}");
        }
        fs::write(&path, "XINGSHU-SYSTEM-CLOCK/0\n").unwrap();
        put(game.path(), false, NOW).unwrap();
        assert_eq!((state_of(game.path()).unwrap(), names(game.path()).len()), ("ready", 1));
    }

    #[test]
    fn a_file_of_another_tool_is_kept_until_the_player_says_so_and_comes_back() {
        let game = tempfile::tempdir().unwrap();
        let root = game.path();
        fs::write(root.join(FILE), "first tool").unwrap();
        assert_eq!(put(root, false, NOW).unwrap_err().code, "SPEED_COMPONENT_TAKEN");
        assert!(!take_away(root).unwrap());
        assert_eq!((state_of(root).unwrap(), fs::read_to_string(root.join(FILE)).unwrap().as_str()), ("other", "first tool"));

        put(root, true, NOW).unwrap();
        assert_eq!(fs::read_to_string(root.join(BACKUP)).unwrap(), "first tool");
        // The other tool was installed again over ours, in a newer version.
        fs::write(root.join(FILE), "second tool").unwrap();
        put(root, true, NOW).unwrap();
        assert_eq!(names(root).len(), 3);
        assert!(take_away(root).unwrap());
        assert_eq!(fs::read_to_string(root.join(FILE)).unwrap(), "second tool");
        assert_eq!(fs::read_to_string(root.join(format!("{BACKUP}.1"))).unwrap(), "first tool");
        assert_eq!(names(root).len(), 2);
    }

    #[test]
    fn a_file_that_made_way_comes_back_after_ours_was_taken_by_somebody_else() {
        let game = tempfile::tempdir().unwrap();
        let root = game.path();
        fs::write(root.join(FILE), "first tool").unwrap();
        put(root, true, NOW).unwrap();
        fs::remove_file(root.join(FILE)).unwrap();
        assert_eq!(component(root, false).unwrap(), Component { state: "none", running: false, kept: true });
        assert!(take_away(root).unwrap());
        assert_eq!(fs::read_to_string(root.join(FILE)).unwrap(), "first tool");
        assert_eq!(component(root, false).unwrap(), Component { state: "other", running: false, kept: false });
        assert!(!take_away(root).unwrap());
    }

    #[test]
    fn a_folder_of_that_name_is_left_alone() {
        let game = tempfile::tempdir().unwrap();
        fs::create_dir(game.path().join(FILE)).unwrap();
        assert_eq!(state_of(game.path()).unwrap(), "other");
        assert!(put(game.path(), false, NOW).is_err() && game.path().join(FILE).is_dir());
    }

    #[test]
    fn ensure_default_installs_upgrades_and_respects_managed_foreign_and_running() {
        let game = tempfile::tempdir().unwrap();
        let root = game.path();
        let exe = root.join("AstralParty_CN.exe");
        // Built-in component itself is a valid 64-bit PE image, so reuse its header bytes for the test exe.
        fs::write(&exe, COMPONENT).unwrap();

        // 1. Running game: never touches disk.
        assert!(!ensure_default_installed_with_settle(root, &exe, true, NOW));
        assert_eq!(state_of(root).unwrap(), "none");

        // 2. Default (no game-speed.ini): auto-installs built-in rev 1 version.dll.
        assert!(ensure_default_installed_with_settle(root, &exe, false, NOW));
        assert_eq!(state_of(root).unwrap(), "ready");
        // Already up to date -> idempotent false.
        assert!(!ensure_default_installed_with_settle(root, &exe, false, NOW));

        // 3. Old rev 0 component -> auto-upgrades to rev 1.
        fs::write(root.join(FILE), "XINGSHU-SYSTEM-CLOCK/0\n").unwrap();
        assert_eq!(state_of(root).unwrap(), "old");
        assert!(ensure_default_installed_with_settle(root, &exe, false, NOW));
        assert_eq!(state_of(root).unwrap(), "ready");

        // 4. Explicit engine=game -> never installs or touches disk.
        assert!(take_away(root).unwrap());
        game_speed::choose_engine(root, false).unwrap();
        assert!(!ensure_default_installed_with_settle(root, &exe, false, NOW));
        assert_eq!(state_of(root).unwrap(), "none");

        // 5. Foreign third-party version.dll -> never overwritten even when system is preferred.
        game_speed::choose_engine(root, true).unwrap();
        fs::write(root.join(FILE), "foreign-loader").unwrap();
        assert!(!ensure_default_installed_with_settle(root, &exe, false, NOW));
        assert_eq!(fs::read_to_string(root.join(FILE)).unwrap(), "foreign-loader");
        assert_eq!(state_of(root).unwrap(), "other");

        // 6. Non-64-bit executable -> never installs.
        fs::remove_file(root.join(FILE)).unwrap();
        fs::write(&exe, b"not-a-pe").unwrap();
        assert!(!ensure_default_installed_with_settle(root, &exe, false, NOW));
        assert_eq!(state_of(root).unwrap(), "none");
    }
}
