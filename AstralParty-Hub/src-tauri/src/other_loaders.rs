//! 游戏程序旁边、会随游戏一起加载的其他插件。
//! 只认文件名，说不准是哪一家放的，所以不自动处理：玩家点头才移到备份文件夹，之后能放回原处。
//! winhttp.dll、BepInEx 这些由安装助手的冲突检查负责，不在这里。
use std::{fs, path::{Path, PathBuf}};

use serde::Serialize;

use crate::{
    desktop_host::State,
    domain::{error::{HubError, HubResult}, installation::GameInstallation},
    extension_center::{self, ExtensionCenter},
    install::gates::ProcessGate,
    launcher,
    security::path_guard::PathGuard,
};

/// 游戏文件夹里本来没有这几个文件，放进去的就会代替系统的那一份先加载。
const NAMES: [&str; 3] = ["version.dll", "dwmapi.dll", "winmm.dll"];
const KEPT: &str = ".xingshu-backup/loaders";
/// 星枢自己的加速组件带着这几个字。
const OWN: &[u8] = b"XINGSHU-SYSTEM-CLOCK/";
/// 星枢的组件不到 1 MB，更大的不用读。
const OWN_MAX: u64 = 8 * 1024 * 1024;

#[derive(Debug, Default, PartialEq, Serialize)]
pub struct OtherLoaders {
    /// 现在会随游戏加载的。
    active: Vec<Loader>,
    /// 由星枢移走、还能放回去的。
    aside: Vec<Loader>,
}

#[derive(Debug, PartialEq, Serialize)]
struct Loader {
    file: String,
    /// 大小和修改时间。同一个文件不变，换了一份就变，用来记住玩家选择过保留的是哪一份。
    stamp: String,
}

fn err(code: &str, message: impl Into<String>) -> HubError {
    HubError::new(code, message, "OTHER_LOADERS").with_recoverable(true)
}

fn within(root: &Path, relative: &str) -> HubResult<PathBuf> {
    PathGuard::ensure_within_root(root, &root.join(relative))
}

/// 链接和文件夹都不算。
fn regular(path: &Path) -> Option<fs::Metadata> {
    fs::symlink_metadata(path).ok().filter(fs::Metadata::is_file)
}

fn is_own(path: &Path, about: &fs::Metadata) -> bool {
    about.len() <= OWN_MAX
        && fs::read(path).is_ok_and(|raw| {
            raw.windows(OWN.len()).any(|part| part == OWN) || crate::external_mods::is_coordinated_speed(&raw)
        })
}

fn loader(folder: &Path, file: &str) -> Option<Loader> {
    let path = folder.join(file);
    let about = regular(&path)?;
    if is_own(&path, &about) {
        return None;
    }
    let changed = about.modified().ok()
        .and_then(|at| at.duration_since(std::time::UNIX_EPOCH).ok())
        .map_or(0, |at| at.as_secs());
    Some(Loader { file: file.into(), stamp: format!("{file}:{}:{changed}", about.len()) })
}

fn look(root: &Path) -> HubResult<OtherLoaders> {
    let kept = within(root, KEPT)?;
    let all = |folder: &Path| NAMES.iter().filter_map(|file| loader(folder, file)).collect();
    Ok(OtherLoaders { active: all(root), aside: all(&kept) })
}

fn unmoved(file: &str, e: std::io::Error) -> HubError {
    if e.kind() == std::io::ErrorKind::PermissionDenied {
        return err("LOADER_DENIED", format!("无法移动游戏文件夹中的 {file}。请确认游戏已退出，并以管理员身份运行星枢后重试。"));
    }
    err("LOADER_MOVE", format!("无法移动游戏文件夹中的 {file}。它可能正被其他程序使用，请关闭那个程序后重试。"))
}

/// 以前移走的同名文件不盖掉，改名留着。返回改成了什么。
fn make_room(place: &Path, file: &str) -> HubResult<Option<PathBuf>> {
    if fs::symlink_metadata(place).is_err() {
        return Ok(None);
    }
    let free = (1..1000).map(|n| place.with_file_name(format!("{file}.{n}")))
        .find(|path| fs::symlink_metadata(path).is_err())
        .ok_or_else(|| err("LOADER_BACKUPS", format!("“{KEPT}”中的 {file} 备份过多，请先整理。")))?;
    fs::rename(place, &free).map_err(|e| unmoved(file, e))?;
    Ok(Some(free))
}

/// 有一个没移成，前面移好的都退回去：玩家看到的是“没有改动”，不会停一半留一半。
fn move_all(root: &Path, files: &[String], restore: bool) -> HubResult<()> {
    let kept = within(root, KEPT)?;
    let mut done: Vec<(PathBuf, PathBuf)> = Vec::new();
    let result = files.iter().try_for_each(|file| {
        let name = NAMES.iter().find(|name| name.eq_ignore_ascii_case(file))
            .ok_or_else(|| err("LOADER_UNKNOWN", "只能处理游戏文件夹中的插件加载文件。"))?;
        let (from, to) = if restore { (kept.join(name), root.join(name)) } else { (root.join(name), kept.join(name)) };
        let folder = if restore { &kept } else { root };
        if loader(folder, name).is_none() {
            return Err(err("LOADER_CHANGED", format!("{name} 已不在原来的位置，请重新检查。")));
        }
        if restore {
            if fs::symlink_metadata(&to).is_ok() {
                return Err(err("LOADER_TAKEN", format!("游戏文件夹中已经有另一个 {name}，没有改动它。")));
            }
        } else {
            fs::create_dir_all(&kept).map_err(|e| unmoved(name, e))?;
            if let Some(older) = make_room(&to, name)? {
                done.push((to.clone(), older));
            }
        }
        fs::rename(&from, &to).map_err(|e| unmoved(name, e))?;
        done.push((from, to));
        Ok(())
    });
    if result.is_err() {
        for (from, to) in done.iter().rev() {
            let _ = fs::rename(to, from);
        }
    }
    result
}

fn change(game: &GameInstallation, files: &[String], restore: bool) -> HubResult<OtherLoaders> {
    let root = extension_center::game_root(game)?;
    if let Some(exe) = &game.executable_path {
        ProcessGate::check_target(Path::new(exe))?;
    }
    move_all(&root, files, restore)?;
    look(&root)
}

#[tauri::command]
pub async fn launcher_other_loaders(installation_id: String, center: State<'_, ExtensionCenter>) -> HubResult<OtherLoaders> {
    let game = extension_center::get_game(&center.db, &installation_id)?;
    tauri::async_runtime::spawn_blocking(move || look(&extension_center::game_root(&game)?))
        .await
        .map_err(|_| err("LOADER_UNFINISHED", "未能检查游戏文件夹，请重试。"))?
}

/// restore 为 false 时移到备份文件夹，为 true 时放回原处。
#[tauri::command]
pub async fn launcher_move_loaders(
    installation_id: String,
    files: Vec<String>,
    restore: bool,
    center: State<'_, ExtensionCenter>,
) -> HubResult<OtherLoaders> {
    let _guard = launcher::INSTALLATION_CHANGE.lock().await;
    let game = extension_center::get_game(&center.db, &installation_id)?;
    tauri::async_runtime::spawn_blocking(move || change(&game, &files, restore))
        .await
        .map_err(|_| err("LOADER_UNFINISHED", "操作未完成，请重新检查游戏文件夹。"))?
}

#[cfg(test)]
mod tests {
    use super::*;

    fn game(files: &[(&str, &[u8])]) -> tempfile::TempDir {
        let dir = tempfile::tempdir().unwrap();
        for (name, raw) in files {
            fs::write(dir.path().join(name), raw).unwrap();
        }
        dir
    }
    fn names(list: &[Loader]) -> Vec<&str> {
        list.iter().map(|item| item.file.as_str()).collect()
    }
    fn list(files: &[&str]) -> Vec<String> {
        files.iter().map(|file| file.to_string()).collect()
    }

    #[test]
    fn only_libraries_that_load_with_the_game_are_listed() {
        let dir = game(&[("GameAssembly.dll", b"game"), ("baselib.dll", b"game"), ("helper.dll", b"other")]);
        assert_eq!(look(dir.path()).unwrap(), OtherLoaders::default());
        fs::write(dir.path().join("dwmapi.dll"), b"one").unwrap();
        fs::write(dir.path().join("version.dll"), b"two").unwrap();
        fs::create_dir(dir.path().join("winmm.dll")).unwrap();
        assert_eq!(names(&look(dir.path()).unwrap().active), ["version.dll", "dwmapi.dll"]);
    }

    #[test]
    fn the_component_of_xingshu_is_never_listed_or_moved() {
        let dir = game(&[("version.dll", b"MZ..XINGSHU-SYSTEM-CLOCK/1\n..")]);
        assert_eq!(look(dir.path()).unwrap(), OtherLoaders::default());
        assert_eq!(move_all(dir.path(), &list(&["version.dll"]), false).unwrap_err().code, "LOADER_CHANGED");
        assert!(dir.path().join("version.dll").is_file());
    }

    #[test]
    fn a_file_goes_aside_and_comes_back_unchanged() {
        let dir = game(&[("version.dll", b"loader"), ("GameAssembly.dll", b"game")]);
        move_all(dir.path(), &list(&["version.dll"]), false).unwrap();
        let after = look(dir.path()).unwrap();
        assert!(after.active.is_empty() && !dir.path().join("version.dll").exists());
        assert_eq!(names(&after.aside), ["version.dll"]);
        move_all(dir.path(), &list(&["version.dll"]), true).unwrap();
        assert_eq!(fs::read(dir.path().join("version.dll")).unwrap(), b"loader");
        assert!(look(dir.path()).unwrap().aside.is_empty());
    }

    #[test]
    fn nothing_is_overwritten_on_either_side() {
        let dir = game(&[("version.dll", b"first")]);
        let files = list(&["version.dll"]);
        move_all(dir.path(), &files, false).unwrap();
        fs::write(dir.path().join("version.dll"), b"second").unwrap();
        assert_eq!(move_all(dir.path(), &files, true).unwrap_err().code, "LOADER_TAKEN");
        assert_eq!(fs::read(dir.path().join("version.dll")).unwrap(), b"second");
        move_all(dir.path(), &files, false).unwrap();
        let kept = dir.path().join(KEPT);
        assert_eq!(fs::read(kept.join("version.dll")).unwrap(), b"second");
        assert_eq!(fs::read(kept.join("version.dll.1")).unwrap(), b"first");
    }

    #[test]
    fn a_failure_puts_the_earlier_files_back() {
        let dir = game(&[("version.dll", b"loader")]);
        assert!(move_all(dir.path(), &list(&["version.dll", "dwmapi.dll"]), false).is_err());
        assert_eq!(names(&look(dir.path()).unwrap().active), ["version.dll"]);

        // 以前停用过的那一份也回到原名，还能恢复。
        move_all(dir.path(), &list(&["version.dll"]), false).unwrap();
        fs::write(dir.path().join("version.dll"), b"newer").unwrap();
        assert!(move_all(dir.path(), &list(&["version.dll", "dwmapi.dll"]), false).is_err());
        assert_eq!(fs::read(dir.path().join("version.dll")).unwrap(), b"newer");
        assert_eq!(fs::read(dir.path().join(KEPT).join("version.dll")).unwrap(), b"loader");
        assert!(!dir.path().join(KEPT).join("version.dll.1").exists());
    }

    #[test]
    fn other_files_of_the_game_cannot_be_named() {
        let dir = game(&[("GameAssembly.dll", b"game")]);
        for file in ["GameAssembly.dll", "../version.dll", "", "winhttp.dll"] {
            assert_eq!(move_all(dir.path(), &list(&[file]), false).unwrap_err().code, "LOADER_UNKNOWN");
        }
        assert!(dir.path().join("GameAssembly.dll").is_file());
    }

    #[test]
    fn the_stamp_follows_the_file() {
        let dir = game(&[("version.dll", b"loader")]);
        let stamp = |dir: &Path| look(dir).unwrap().active[0].stamp.clone();
        let before = stamp(dir.path());
        assert_eq!(before, stamp(dir.path()));
        fs::write(dir.path().join("version.dll"), b"a longer loader").unwrap();
        assert_ne!(before, stamp(dir.path()));
    }
}
