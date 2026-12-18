//! Application updates are separate from game runtime installation.
use crate::domain::error::{HubError, HubResult};
use serde_json::{json, Value};
use std::{path::{Path, PathBuf}, process::Stdio, sync::atomic::{AtomicBool, Ordering}, time::Duration};
use tauri::{Manager, State};
use tokio::{io::{AsyncBufReadExt, AsyncWriteExt, BufReader}, process::Command, sync::Mutex};

#[derive(Default)]
pub struct AppUpdater {
    gate: Mutex<()>,
    prepared: Mutex<Option<PreparedUpdate>>,
}

#[derive(Clone)]
struct PreparedUpdate {
    cache: PathBuf,
    target: UpdateTarget,
    sequence: i64,
    preview: bool,
    version: String,
}
const BUILD: &str = include_str!("update_build.json");
const WORKER: &[u8] = include_bytes!(concat!(env!("OUT_DIR"), "/XingShuUpdate.exe"));
fn error(s: impl Into<String>) -> HubError { HubError::new("APP_UPDATE", s, "HUB").with_recoverable(true) }
fn busy(s: impl Into<String>) -> HubError {
    HubError::new("UPDATE_BUSY", s, "HUB").with_recoverable(true)
}

fn identity() -> Value {
    if cfg!(feature = "launcher-preview") {
        return json!({"version":"0.1.6-launcher-preview.1","sequence":2026112001});
    }
    serde_json::from_str(BUILD).expect("invalid build identity")
}
// Only the freshly launched, expected build can acknowledge this worker's attempt.
// No path from the environment or WebView is accepted.
fn startup_token() -> Option<String> {
    let token = std::env::var("XINGSHU_UPDATE_TOKEN").ok()?;
    let sequence = std::env::var("XINGSHU_UPDATE_SEQUENCE").ok()?.parse::<i64>().ok()?;
    (token.len() == 32 && token.bytes().all(|b| b.is_ascii_hexdigit())
        && identity()["sequence"].as_i64() == Some(sequence)).then_some(token)
}

pub(crate) fn close_after_probe() -> bool {
    startup_token().is_some() && std::env::var("XINGSHU_UPDATE_CLOSE").as_deref() == Ok("1")
}

fn write_startup_signal(kind: &str) -> HubResult<()> {
    use std::io::Write;
    let Some(token) = startup_token() else { return Ok(()) };
    let exe = std::env::current_exe().map_err(|e| error(e.to_string()))?;
    let dir = exe.parent().ok_or_else(|| error("无法定位星枢目录"))?;
    if !dir.join(format!(".xingshu-launch-{token}")).is_file() {
        return Ok(());
    }
    let receipt = dir.join(format!(".xingshu-{kind}-{token}"));
    std::fs::OpenOptions::new().create_new(true).write(true).open(receipt)
        .and_then(|mut file| {
            write!(file, "{}", std::process::id())?;
            file.sync_all()
        })
        .map_err(|e| error(e.to_string()))
}

static UI_MOUNTED: AtomicBool = AtomicBool::new(false);

#[tauri::command]
pub fn mark_app_ui_mounted() {
    UI_MOUNTED.store(true, Ordering::SeqCst);
}

pub(crate) fn note_main_close() {
    // A close request alone is not a successful start. Require the UI shell to
    // have mounted (preventing blank/crashed WebView builds shown by the splash
    // watchdog from committing) and let the worker verify a clean exit from the
    // exact process it launched.
    if !close_after_probe() && UI_MOUNTED.load(Ordering::SeqCst) {
        let _ = write_startup_signal("closed");
    }
}

#[tauri::command]
pub fn confirm_app_update_startup(app: tauri::AppHandle) -> HubResult<()> {
    write_startup_signal("ready")?;
    if close_after_probe() {
        crate::hide_main_tray(&app);
        app.exit(0);
    }
    Ok(())
}

fn ensure_updates_enabled() -> HubResult<()> {
    if close_after_probe() {
        return Err(error("正在确认新版启动状态。"));
    }
    if cfg!(feature = "launcher-preview") {
        return Err(error("启动器预览版使用完整安装包更新。"));
    }
    Ok(())
}
#[derive(Clone, Debug, PartialEq, Eq)]
enum UpdateTarget {
    Portable(PathBuf),
    Installed(PathBuf),
}

// A portable copy and an installed Hub share the WebView profile. Scope only
// the attempt marker to the canonical target and avoid exposing local paths.
fn installation_id(target: &UpdateTarget) -> String {
    use sha2::{Digest, Sha256};
    let (layout, path) = match target {
        UpdateTarget::Portable(root) => ("portable", root),
        UpdateTarget::Installed(root) => ("installed", root),
    };
    let id = format!("{layout}:{}", path.to_string_lossy().to_lowercase());
    hex::encode(Sha256::digest(id.as_bytes()))
}

fn installed_location() -> Option<String> {
    use winreg::{RegKey, enums::HKEY_CURRENT_USER};
    let key = RegKey::predef(HKEY_CURRENT_USER)
        .open_subkey(r"Software\Microsoft\Windows\CurrentVersion\Uninstall\XingShu Hub").ok()?;
    key.get_value("InstallLocation").ok()
}

fn resolve_target(exe: &Path, registered: Option<&str>) -> HubResult<UpdateTarget> {
    let dir = exe.parent().ok_or_else(|| error("Hub 目录无效"))?;
    if !exe.file_name().is_some_and(|s| s.eq_ignore_ascii_case("xingshu-hub.exe")) {
        return Err(error("请从正式发布的星枢 Hub 启动更新。"));
    }
    let canonical = dunce::canonicalize(dir).map_err(|e| error(e.to_string()))?;
    // NSIS 的 InstallLocation 可能带双引号。只允许当前用户已登记、带卸载程序的目录。
    if let Some(path) = registered.map(|s| Path::new(s.trim().trim_matches('"'))) {
        if path.is_absolute() && dir.join("uninstall.exe").is_file()
            && dunce::canonicalize(path).is_ok_and(|p| p == canonical)
        {
            return Ok(UpdateTarget::Installed(canonical));
        }
    }
    if dir.file_name().is_some_and(|s| s.eq_ignore_ascii_case("Hub"))
        && let Some(root) = dir.parent().filter(|p| p.join("release.json").is_file())
    {
        return dunce::canonicalize(root).map(UpdateTarget::Portable).map_err(|e| error(e.to_string()));
    }
    Err(error("请从已安装的星枢 Hub 或完整解压的电脑版启动。"))
}

fn update_target() -> HubResult<UpdateTarget> {
    let exe = std::env::current_exe().map_err(|e| error(e.to_string()))?;
    resolve_target(&exe, installed_location().as_deref())
}
// The single-instance mutex is released when the old Hub exits. The updater
// holds the package lock across that gap, including recovery and first launch.
pub(crate) fn allow_startup() -> HubResult<bool> {
    let exe = std::env::current_exe().map_err(|e| error(e.to_string()))?;
    if !exe.file_name().is_some_and(|s| s.eq_ignore_ascii_case("xingshu-hub.exe")) {
        return Ok(true);
    }
    let dir = exe.parent().ok_or_else(|| error("Hub 目录无效"))?;
    let (root, installed) = match resolve_target(&exe, installed_location().as_deref()) {
        Ok(UpdateTarget::Installed(path)) => (path, true),
        Ok(UpdateTarget::Portable(path)) => (path, false),
        // An interrupted portable write may leave release.json unavailable.
        Err(_) if dir.file_name().is_some_and(|s| s.eq_ignore_ascii_case("Hub")) => {
            let Some(parent) = dir.parent() else { return Ok(true) };
            (dunce::canonicalize(parent).map_err(|e| error(e.to_string()))?, false)
        }
        Err(_) => return Ok(true),
    };
    match startup_action(&root, dir, startup_token().as_deref())? {
        StartupAction::Launch => Ok(true),
        StartupAction::Blocked => Ok(false),
        StartupAction::Recover => {
            start_recovery(&root, installed)?;
            Ok(false)
        }
    }
}

#[derive(Debug, PartialEq, Eq)]
enum StartupAction { Launch, Blocked, Recover }

fn startup_action(root: &Path, dir: &Path, token: Option<&str>) -> HubResult<StartupAction> {
    let pending = root.join(".xingshu-updates").join("pending.bin");
    match std::fs::File::open(root.join(".xingshu-update.lock")) {
        Err(e) if e.raw_os_error() == Some(32) => {
            // ERROR_SHARING_VIOLATION. Only the child of this attempt may pass the lock.
            let permitted = token.is_some_and(|id| {
                pending.is_file() && dir.join(format!(".xingshu-launch-{id}")).is_file()
            });
            return Ok(if permitted { StartupAction::Launch } else { StartupAction::Blocked });
        }
        Err(e) if e.kind() != std::io::ErrorKind::NotFound => return Err(error(e.to_string())),
        _ => {}
    }
    if pending.try_exists().map_err(|e| error(e.to_string()))? {
        return Ok(StartupAction::Recover);
    }
    Ok(StartupAction::Launch)
}

// The embedded worker verifies the requesting EXE and takes the same exclusive
// lock as --apply before acknowledging. It cannot replace a live executable.
fn start_recovery(root: &Path, installed: bool) -> HubResult<()> {
    use std::io::{BufRead, Write};
    #[cfg(windows)]
    use std::os::windows::process::CommandExt;

    let (dir, exe) = worker()?;
    let mut command = std::process::Command::new(exe);
    command.arg("--recover").stdin(Stdio::piped()).stdout(Stdio::piped()).stderr(Stdio::null());
    #[cfg(windows)]
    command.creation_flags(0x08000000);
    let mut child = command.spawn().map_err(|e| error(e.to_string()))?;
    let target = if installed { UpdateTarget::Installed(root.to_owned()) } else { UpdateTarget::Portable(root.to_owned()) };
    let request = json!({"root": root, "installed": installed, "pid": std::process::id(),
        "installationId":installation_id(&target), "currentVersion":identity()["version"]});
    let mut input = child.stdin.take().ok_or_else(|| {
        let _ = child.kill();
        let _ = child.wait();
        error("无法连接恢复工具")
    })?;
    if let Err(e) = writeln!(input, "{request}") {
        let _ = child.kill();
        let _ = child.wait();
        return Err(error(e.to_string()));
    }
    drop(input);
    let stdout = child.stdout.take().ok_or_else(|| {
        let _ = child.kill();
        let _ = child.wait();
        error("无法读取恢复状态")
    })?;
    let (tx, rx) = std::sync::mpsc::channel();
    std::thread::spawn(move || {
        let mut line = String::new();
        let res = std::io::BufReader::new(stdout).read_line(&mut line).map(|_| line);
        let _ = tx.send(res);
    });
    match rx.recv_timeout(Duration::from_secs(15)) {
        Ok(Ok(line)) if serde_json::from_str::<Value>(&line).ok().is_some_and(|v| v["ready"] == true) => {
            let _ = dir.keep();
            Ok(())
        }
        Ok(Ok(_)) => {
            let _ = child.kill();
            let _ = child.wait();
            Err(error("更新恢复未就绪，请关闭其他星枢窗口后再试。"))
        }
        Ok(Err(e)) => {
            let _ = child.kill();
            let _ = child.wait();
            Err(error(e.to_string()))
        }
        Err(_) => {
            let _ = child.kill();
            let _ = child.wait();
            Err(error("更新恢复响应超时，请关闭其他星枢窗口后再试。"))
        }
    }
}

fn worker() -> HubResult<(tempfile::TempDir, PathBuf)> {
    // A handoff helper remains locked after the parent exits. Its next run can
    // reclaim this marked directory alongside abandoned staging directories.
    let base = dirs::cache_dir().ok_or_else(|| error("无法定位更新缓存"))?
        .join("XingShu").join("Updates");
    std::fs::create_dir_all(&base).map_err(|e| error(e.to_string()))?;
    let dir = tempfile::Builder::new().prefix("worker-").rand_bytes(16).tempdir_in(base)
        .map_err(|e| error(e.to_string()))?;
    std::fs::write(dir.path().join(".hub-worker"), b"1").map_err(|e| error(e.to_string()))?;
    let exe = dir.path().join("XingShuUpdate.exe");
    std::fs::write(&exe, WORKER).map_err(|e| error(e.to_string()))?;
    Ok((dir, exe))
}
async fn run(
    mode: &str, mut request: Value, seconds: u64, progress: Option<tauri::ipc::Channel<Value>>,
) -> HubResult<Value> {
    let target = update_target().ok();
    request["installationId"] = json!(target.as_ref().map(installation_id));
    request["currentVersion"] = identity()["version"].clone();
    let (_dir, exe) = worker()?;
    let mut command = Command::new(exe);
    command.arg(mode).stdin(Stdio::piped()).stdout(Stdio::piped()).stderr(Stdio::null()).kill_on_drop(true);
    #[cfg(windows)] command.creation_flags(0x08000000);
    let mut child = command.spawn().map_err(|e| error(e.to_string()))?;
    let mut input = child.stdin.take().ok_or_else(|| error("无法连接更新工具"))?;
    input.write_all(format!("{}\n", request).as_bytes()).await.map_err(|e| error(e.to_string()))?;
    drop(input);
    // Each progress message and the final response occupy one UTF-8 JSON line.
    // The timeout covers the whole job, not just the gap between messages.
    let stdout = child.stdout.take().ok_or_else(|| error("无法读取下载进度"))?;
    let read = async {
        let mut lines = BufReader::new(stdout).lines();
        let mut response = None;
        while let Some(line) = lines.next_line().await.map_err(|e| error(e.to_string()))? {
            let item: Value = serde_json::from_str(&line).map_err(|_| error("更新服务返回无效内容。"))?;
            if let Some(data) = item.get("progress") {
                if let Some(channel) = &progress {
                    let _ = channel.send(data.clone());
                }
            } else {
                response = Some(item);
            }
        }
        let status = child.wait().await.map_err(|e| error(e.to_string()))?;
        let result = response.ok_or_else(|| error("更新服务没有返回结果。"))?;
        if let Some(e) = result.get("error").and_then(Value::as_str) { return Err(error(e)); }
        if !status.success() { return Err(error("更新服务未能完成操作。")); }
        Ok(result)
    };
    let mut result = tokio::time::timeout(Duration::from_secs(seconds), read).await
        .map_err(|_| error("更新服务响应超时，请稍后重试。"))??;
    result["currentVersion"] = identity()["version"].clone();
    result["canApply"] = Value::Bool(target.is_some());
    result["installationId"] = json!(target.as_ref().map(installation_id));
    Ok(result)
}
#[tauri::command]
pub async fn check_app_update(state: State<'_, AppUpdater>, preview: bool) -> HubResult<Value> {
    ensure_updates_enabled()?;
    let _guard = state.gate.try_lock().map_err(|_| error("已有更新任务正在处理。"))?;
    run("--check", json!({"current":identity()["sequence"],"preview":preview}), 30, None).await
}
#[tauri::command]
pub async fn prepare_app_update(
    state: State<'_, AppUpdater>, preview: bool, sequence: i64,
    progress: tauri::ipc::Channel<Value>, cached_only: Option<bool>,
) -> HubResult<Value> {
    ensure_updates_enabled()?;
    let _guard = state.gate.try_lock().map_err(|_| error("已有更新任务正在处理。"))?;
    let target = update_target()?;
    *state.prepared.lock().await = None;
    let cache_only = cached_only.unwrap_or(false);
    let mut result = run("--download", json!({"current":identity()["sequence"],"preview":preview,
        "sequence":sequence, "cachedOnly":cache_only}), 1800, Some(progress)).await?;
    if cache_only && result["reusedCache"] != true {
        return Ok(result);
    }
    let cache = result.get("cache").and_then(Value::as_str).ok_or_else(|| error("更新未完成暂存。"))?;
    if result["release"]["sequence"].as_i64() != Some(sequence) || !result["checkWarning"].is_null() {
        return Err(error("更新版本已变化，请重新检查。"));
    }
    let version = result["release"]["version"].as_str().ok_or_else(|| error("更新版本缺失"))?;
    *state.prepared.lock().await = Some(PreparedUpdate {
        cache: PathBuf::from(cache), target, sequence, preview, version: version.to_owned(),
    });
    result.as_object_mut().unwrap().remove("cache");
    Ok(result)
}
// Multiple mod jobs may run concurrently, but a restart must exclude all of them.
static MOD_JOBS: tokio::sync::RwLock<()> = tokio::sync::RwLock::const_new(());
pub(crate) type ModFileGuard = (std::fs::File, tokio::sync::RwLockReadGuard<'static, ()>);

pub(crate) fn mod_job() -> HubResult<tokio::sync::RwLockReadGuard<'static, ()>> {
    MOD_JOBS.try_read().map_err(|_| error("启动器正在更新，请重启后再试。"))
}

async fn game_closed() -> HubResult<bool> {
    tokio::task::spawn_blocking(|| {
        crate::platform::windows::process::find_running_game_processes().is_empty()
    }).await.map_err(|_| error("无法确认游戏是否已退出，已暂停自动安装。"))
}

#[tauri::command]
pub async fn app_update_idle(android: State<'_, crate::android_installer::AndroidInstaller>) -> HubResult<bool> {
    ensure_updates_enabled()?;
    if android.is_busy() || crate::launcher::INSTALLATION_CHANGE.try_lock().is_err()
        || MOD_JOBS.try_write().is_err() {
        return Ok(false);
    }
    game_closed().await
}

#[tauri::command]
pub async fn apply_app_update(
    app: tauri::AppHandle,
    state: State<'_, AppUpdater>,
    android: State<'_, crate::android_installer::AndroidInstaller>,
    automatic: Option<bool>,
    allow_preview: Option<bool>,
    on_exit: Option<bool>,
) -> HubResult<()> {
    ensure_updates_enabled()?;
    let _guard = state.gate.try_lock().map_err(|_| busy("已有更新任务正在处理。"))?;
    let automatic = automatic.unwrap_or(false);
    let on_exit = on_exit.unwrap_or(false);
    let prepared = state.prepared.lock().await.clone().ok_or_else(|| error("请先下载并校验更新。"))?;
    let result = hand_off_update(&app, &state, &android, &prepared, automatic, on_exit, allow_preview.unwrap_or(false)).await;
    if let Err(failure) = &result {
        // Until commit the parent owns error reporting, including game/phone locks and timeouts.
        // Skip recording benign automatic deferrals (game running, window unfocused, etc.).
        if !(automatic && failure.code == "UPDATE_BUSY") {
            write_preflight_failure(&prepared, failure).await;
        }
    }
    result
}

struct AbortChild(Option<tokio::process::Child>);
impl Drop for AbortChild {
    fn drop(&mut self) {
        if let Some(mut child) = self.0.take() {
            let _ = child.start_kill();
        }
    }
}

async fn hand_off_update(
    app: &tauri::AppHandle, state: &AppUpdater, android: &crate::android_installer::AndroidInstaller,
    prepared: &PreparedUpdate, automatic: bool, on_exit: bool, allow_preview: bool,
) -> HubResult<()> {
    let PreparedUpdate { cache, target, sequence, preview, .. } = prepared;
    if *target != update_target()? {
        return Err(error("启动器安装位置已变化，请重新检查更新。"));
    }
    let install_id = installation_id(target);
    let (root, installed) = match target {
        UpdateTarget::Portable(dir) => (dir, false),
        UpdateTarget::Installed(dir) => (dir, true),
    };
    // The countdown is advisory. Recheck under the install locks just before handing off.
    let _launcher = crate::launcher::INSTALLATION_CHANGE.try_lock()
        .map_err(|_| busy("有启动、安装或还原任务正在进行，请稍后更新。"))?;
    let _mods = MOD_JOBS.try_write().map_err(|_| busy("模组任务尚未结束，请稍后更新。"))?;
    if (automatic || on_exit) && !game_closed().await? {
        return Err(busy(if on_exit {
            "游戏正在运行，已取消本次退出安装。"
        } else {
            "游戏正在运行，已取消本次自动重启。"
        }));
    }
    if android.is_busy() {
        return Err(busy("手机安装或连接操作尚未结束。"));
    }
    let _phone_guard = android.pause_for_app_update().await?;
    let (dir, exe) = worker()?;
    let mut command = Command::new(exe);
    command.arg("--apply").stdin(Stdio::piped()).stdout(Stdio::piped()).stderr(Stdio::null());
    #[cfg(windows)] command.creation_flags(0x08000000);
    let mut child = AbortChild(Some(command.spawn().map_err(|e| error(e.to_string()))?));
    let mut input = child.0.as_mut().and_then(|c| c.stdin.take()).ok_or_else(|| error("无法连接更新工具"))?;
    let request = json!({
        "cache":cache, "root":root, "installed":installed, "sequence":sequence,
        "pid":std::process::id(), "current":identity()["sequence"], "preview":preview,
        "automatic":automatic, "onExit":on_exit, "allowPreview":allow_preview,
        "installationId":install_id, "currentVersion":identity()["version"]
    });
    input.write_all(format!("{request}\n").as_bytes()).await.map_err(|e| error(e.to_string()))?;
    let mut line = String::new();
    let stdout = child.0.as_mut().and_then(|c| c.stdout.take()).ok_or_else(|| error("无法读取更新工具状态"))?;
    tokio::time::timeout(Duration::from_secs(120), BufReader::new(stdout).read_line(&mut line)).await
        .map_err(|_| busy("更新准备超时，Hub 保持运行。"))?.map_err(|e| error(e.to_string()))?;
    let ready: Value = serde_json::from_str(&line).map_err(|_| error("更新工具未就绪。"))?;
    if ready.get("ready").and_then(Value::as_bool) != Some(true) {
        let message = ready.get("error").and_then(Value::as_str).unwrap_or("更新工具未就绪。");
        return Err(match ready.get("code").and_then(Value::as_str) {
            Some("UPDATE_BUSY") => busy(message),
            Some("UPDATE_STALE") => {
                *state.prepared.lock().await = None;
                HubError::new("UPDATE_STALE", message, "HUB").with_recoverable(true)
            }
            _ => error(message),
        });
    }
    // A worker cannot install without this second message, even on timeout or a late IPC reply.
    if (automatic || on_exit) && !game_closed().await? {
        return Err(busy(if on_exit {
            "游戏已启动，已暂停退出安装。"
        } else {
            "游戏已启动，已暂停更新。"
        }));
    }
    if automatic && !app.get_webview_window("main").is_some_and(|window| {
        window.is_focused().unwrap_or(false) && window.is_visible().unwrap_or(false)
            && !window.is_minimized().unwrap_or(true)
    }) {
        return Err(busy("星枢已切换到后台，已暂停更新。"));
    }
    input.write_all(b"commit\n").await.map_err(|e| error(e.to_string()))?;
    drop(input);
    // Disarm abort guard now that the worker has been committed and owns the restart.
    child.0 = None;
    // The child is now waiting for this process to exit. Keep its embedded helper on disk.
    let _ = dir.keep();
    crate::hide_main_tray(&app);
    app.exit(0);
    Ok(())
}
fn history_path(target: &UpdateTarget) -> HubResult<PathBuf> {
    Ok(dirs::cache_dir().ok_or_else(|| error("无法定位更新记录"))?
        .join("XingShu").join("Updates").join(format!("history-{}.json", installation_id(target))))
}

async fn read_history(file: &Path) -> HubResult<Vec<Value>> {
    let meta = match tokio::fs::symlink_metadata(file).await {
        Ok(meta) => meta,
        Err(e) if e.kind() == std::io::ErrorKind::NotFound => return Ok(Vec::new()),
        Err(e) => return Err(error(e.to_string())),
    };
    if !meta.is_file() || meta.len() > 1024 * 1024 { return Ok(Vec::new()); }
    let bytes = tokio::fs::read(file).await.map_err(|e| error(e.to_string()))?;
    match serde_json::from_slice::<Vec<Value>>(&bytes) {
        Ok(items) => Ok(items.into_iter().filter(|v| v.is_object()).collect()),
        Err(_) => Ok(Vec::new()),
    }
}

async fn write_preflight_failure(prepared: &PreparedUpdate, failure: &HubError) {
    let Ok(file) = history_path(&prepared.target) else { return };
    let mut entries = read_history(&file).await.unwrap_or_default();
    entries.push(json!({
        "at":chrono::Utc::now().to_rfc3339_opts(chrono::SecondsFormat::Millis, true),
        "status":"failed", "previous":identity()["version"], "version":prepared.version,
        "detail":failure.message.chars().take(400).collect::<String>(), "removed":0
    }));
    entries.drain(..entries.len().saturating_sub(100));
    // Keep diagnostics best-effort. The update gate excludes other writers until handoff.
    let _ = tokio::task::spawn_blocking(move || -> std::io::Result<()> {
        let Some(parent) = file.parent() else { return Ok(()) };
        std::fs::create_dir_all(parent)?;
        let temp = tempfile::NamedTempFile::new_in(parent)?;
        serde_json::to_writer(temp.as_file(), &entries)?;
        temp.persist(&file).map_err(|e| e.error)?;
        Ok(())
    }).await;
}

#[tauri::command]
pub async fn get_app_update_history() -> HubResult<Vec<Value>> {
    let Ok(target) = update_target() else { return Ok(Vec::new()) };
    let entries = read_history(&history_path(&target)?).await?;
    Ok(entries.into_iter().rev().take(100).collect())
}

#[tauri::command]
pub fn get_app_build() -> Value { identity() }

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn attempt_ids_are_stable_per_layout_and_directory() {
        let a = UpdateTarget::Installed(PathBuf::from(r"D:\Hub"));
        let b = UpdateTarget::Installed(PathBuf::from(r"d:\HUB"));
        let c = UpdateTarget::Portable(PathBuf::from(r"D:\Hub"));
        let d = UpdateTarget::Portable(PathBuf::from(r"D:\Other"));
        assert_eq!(installation_id(&a), installation_id(&b));
        assert_ne!(installation_id(&a), installation_id(&c));
        assert_ne!(installation_id(&c), installation_id(&d));
    }

    #[cfg(windows)]
    #[test]
    fn exclusive_package_lock_blocks_clicks_until_recovery_or_commit() {
        use std::os::windows::fs::OpenOptionsExt;
        let temp = tempfile::tempdir().unwrap();
        let root = temp.path();
        let dir = root.join("Hub");
        std::fs::create_dir(&dir).unwrap();
        let pending = root.join(".xingshu-updates").join("pending.bin");
        std::fs::create_dir(pending.parent().unwrap()).unwrap();
        let action = |token: Option<&str>| startup_action(root, &dir, token).unwrap();
        assert_eq!(action(None), StartupAction::Launch);
        let lock = std::fs::OpenOptions::new().create_new(true).write(true).share_mode(0)
            .open(root.join(".xingshu-update.lock")).unwrap();
        assert_eq!(action(None), StartupAction::Blocked);
        std::fs::write(&pending, b"record").unwrap();
        std::fs::write(dir.join(".xingshu-launch-this"), []).unwrap();
        assert_eq!(action(None), StartupAction::Blocked);
        assert_eq!(action(Some("other")), StartupAction::Blocked);
        assert_eq!(action(Some("this")), StartupAction::Launch);
        drop(lock);
        assert_eq!(action(Some("this")), StartupAction::Recover);
        std::fs::remove_file(pending).unwrap();
        assert_eq!(action(None), StartupAction::Launch);
    }

    #[test]
    fn mod_jobs_exclude_restart_in_both_directions() {
        let job = mod_job().unwrap();
        assert!(mod_job().is_ok());
        assert!(MOD_JOBS.try_write().is_err());
        drop(job);
        let _restart = MOD_JOBS.try_write().unwrap();
        assert!(mod_job().is_err());
    }

    #[test]
    fn only_registered_installs_and_complete_portable_packages_are_eligible() {
        let temp = tempfile::tempdir().unwrap();
        let dir = temp.path().join("XingShu Hub");
        std::fs::create_dir(&dir).unwrap();
        let exe = dir.join("xingshu-hub.exe");
        let location = format!("\"{}\"", dir.display());
        assert!(resolve_target(&exe, Some(&location)).is_err());
        std::fs::write(dir.join("uninstall.exe"), []).unwrap();
        assert!(resolve_target(&exe, None).is_err());
        assert!(resolve_target(&exe, temp.path().to_str()).is_err());
        assert!(resolve_target(&dir.join("other.exe"), Some(&location)).is_err());
        assert!(matches!(resolve_target(&exe, Some(&location)), Ok(UpdateTarget::Installed(_))));
        let hub = temp.path().join("Hub");
        std::fs::create_dir(&hub).unwrap();
        let portable = hub.join("xingshu-hub.exe");
        assert!(resolve_target(&portable, None).is_err());
        std::fs::write(temp.path().join("release.json"), []).unwrap();
        assert!(matches!(resolve_target(&portable, Some(&location)), Ok(UpdateTarget::Portable(_))));
    }

    #[tokio::test]
    async fn corrupt_history_returns_empty_and_filters_non_objects() {
        let temp = tempfile::tempdir().unwrap();
        let corrupt = temp.path().join("corrupt.json");
        std::fs::write(&corrupt, b"{not valid json").unwrap();
        assert!(read_history(&corrupt).await.unwrap().is_empty());

        let mixed = temp.path().join("mixed.json");
        std::fs::write(&mixed, br#"[{"status":"installed"}, 123, null, "bad"]"#).unwrap();
        let parsed = read_history(&mixed).await.unwrap();
        assert_eq!(parsed.len(), 1);
        assert_eq!(parsed[0]["status"], "installed");
    }

    #[test]
    fn ui_mounted_flag_is_set_by_command() {
        UI_MOUNTED.store(false, Ordering::SeqCst);
        assert!(!UI_MOUNTED.load(Ordering::SeqCst));
        mark_app_ui_mounted();
        assert!(UI_MOUNTED.load(Ordering::SeqCst));
    }
}
