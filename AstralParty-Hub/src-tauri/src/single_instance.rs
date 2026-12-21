//! OS-level single-instance guard & authenticated loopback activation/deep-link
//! IPC for XingShu Hub on Windows.
//!
//! Prevents accidental dual launches from silently failing to bind the canonical
//! local bridge port (`127.0.0.1:25890`) and forwards `xingshu://` protocol
//! invocations directly to the running primary instance (even when minimized to
//! the system tray).

#[cfg(windows)]
use std::ffi::c_void;
use std::io::{BufRead, BufReader, Write};
use std::net::{SocketAddr, TcpStream};
use std::path::{Path, PathBuf};
use std::time::Duration;

use serde::{Deserialize, Serialize};

pub const DEFAULT_INSTANCE_MUTEX_NAME: &str = "Local\\XingShuHub_SingleInstance_v1";

#[derive(Debug, PartialEq, Eq)]
pub enum InstanceLockError {
    AlreadyRunning,
    OsFailure(u32),
}

pub struct SingleInstanceLock {
    #[cfg(windows)]
    handle: isize,
}

impl Drop for SingleInstanceLock {
    fn drop(&mut self) {
        cleanup_own_ipc_discovery_file();
        #[cfg(windows)]
        {
            if self.handle != 0 && self.handle != -1 {
                unsafe {
                    win32::CloseHandle(self.handle as *mut c_void);
                }
                self.handle = 0;
            }
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
struct IpcDiscovery {
    port: u16,
    nonce: String,
    pid: u32,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
struct IpcActivateRequest {
    nonce: String,
    action: String,
    #[serde(default)]
    deep_link: Option<String>,
}

fn ipc_discovery_path() -> Option<PathBuf> {
    dirs::data_local_dir().map(|d| d.join("XingShu-Hub").join("instance-ipc.json"))
}

fn constant_time_eq(a: &str, b: &str) -> bool {
    let ab = a.as_bytes();
    let bb = b.as_bytes();
    if ab.len() != bb.len() {
        return false;
    }
    let mut diff = 0u8;
    for (x, y) in ab.iter().zip(bb.iter()) {
        diff |= x ^ y;
    }
    diff == 0
}

fn write_ipc_discovery_file(path: &Path, port: u16, nonce: &str) {
    if let Some(parent) = path.parent() {
        let _ = std::fs::create_dir_all(parent);
    }
    let payload = IpcDiscovery {
        port,
        nonce: nonce.to_string(),
        pid: std::process::id(),
    };
    if let Ok(bytes) = serde_json::to_vec(&payload) {
        if let Some(parent) = path.parent() {
            if let Ok(mut tmp) = tempfile::NamedTempFile::new_in(parent) {
                if tmp.write_all(&bytes).and_then(|_| tmp.as_file().sync_all()).is_ok() {
                    let _ = tmp.persist(path);
                    return;
                }
            }
        }
        let _ = std::fs::write(path, bytes);
    }
}

fn cleanup_own_ipc_discovery_file() {
    let Some(path) = ipc_discovery_path() else {
        return;
    };
    let Ok(raw) = std::fs::read(&path) else {
        return;
    };
    if let Ok(info) = serde_json::from_slice::<IpcDiscovery>(&raw) {
        if info.pid == std::process::id() {
            let _ = std::fs::remove_file(&path);
        }
    }
}

fn forward_via_ipc_file(path: &Path, deep_link_uri: Option<&str>) -> bool {
    let Ok(raw) = std::fs::read(path) else {
        return false;
    };
    let Ok(info) = serde_json::from_slice::<IpcDiscovery>(&raw) else {
        return false;
    };
    if info.port == 0 || info.nonce.len() < 16 {
        return false;
    }
    let addr: SocketAddr = ([127, 0, 0, 1], info.port).into();
    let Ok(mut stream) = TcpStream::connect_timeout(&addr, Duration::from_millis(800)) else {
        return false;
    };
    let _ = stream.set_read_timeout(Some(Duration::from_millis(1000)));
    let _ = stream.set_write_timeout(Some(Duration::from_millis(1000)));

    let req = IpcActivateRequest {
        nonce: info.nonce,
        action: "activate".to_string(),
        deep_link: deep_link_uri.map(|s| s.to_string()),
    };
    let Ok(mut line) = serde_json::to_string(&req) else {
        return false;
    };
    line.push('\n');
    if stream.write_all(line.as_bytes()).is_err() || stream.flush().is_err() {
        return false;
    }

    let mut reader = BufReader::new(stream);
    let mut resp = String::new();
    if reader.read_line(&mut resp).is_err() {
        return false;
    }
    resp.contains("\"ok\":true")
}

/// Attempts to forward activation (and optional `xingshu://` URI) to the running
/// primary Hub instance via authenticated loopback IPC.
pub fn try_forward_to_existing_instance(deep_link_uri: Option<&str>) -> bool {
    let Some(path) = ipc_discovery_path() else {
        return false;
    };
    let max_attempts = if deep_link_uri.is_some() { 4 } else { 2 };
    for attempt in 0..max_attempts {
        if forward_via_ipc_file(&path, deep_link_uri) {
            return true;
        }
        if attempt + 1 < max_attempts {
            std::thread::sleep(Duration::from_millis(150));
        }
    }
    false
}

/// Starts the primary instance's loopback activation/deep-link IPC listener.
pub fn start_instance_ipc_listener<F>(app_handle: tauri::AppHandle, on_activate: F)
where
    F: Fn(tauri::AppHandle, Option<String>) + Send + Sync + 'static,
{
    let Some(path) = ipc_discovery_path() else {
        return;
    };
    let nonce = format!(
        "{}{}",
        uuid::Uuid::new_v4().simple(),
        uuid::Uuid::new_v4().simple()
    );
    let callback = std::sync::Arc::new(on_activate);
    tauri::async_runtime::spawn(async move {
        let Ok(listener) = tokio::net::TcpListener::bind("127.0.0.1:0").await else {
            return;
        };
        let Ok(local_addr) = listener.local_addr() else {
            return;
        };
        write_ipc_discovery_file(&path, local_addr.port(), &nonce);

        loop {
            let Ok((stream, _peer)) = listener.accept().await else {
                tokio::time::sleep(Duration::from_millis(50)).await;
                continue;
            };
            let expected_nonce = nonce.clone();
            let handle = app_handle.clone();
            let cb = callback.clone();
            tauri::async_runtime::spawn(async move {
                use tokio::io::{AsyncBufReadExt, AsyncReadExt, AsyncWriteExt};
                let (reader_half, mut writer_half) = stream.into_split();
                let mut reader = tokio::io::BufReader::new(reader_half.take(4096));
                let mut line = String::new();
                let read_res = tokio::time::timeout(
                    Duration::from_millis(1200),
                    reader.read_line(&mut line),
                )
                .await;
                let Ok(Ok(n)) = read_res else {
                    return;
                };
                if n == 0 {
                    return;
                }
                let Ok(req) = serde_json::from_str::<IpcActivateRequest>(line.trim()) else {
                    let _ = writer_half.write_all(b"{\"ok\":false}\n").await;
                    return;
                };
                if req.action != "activate" || !constant_time_eq(&req.nonce, &expected_nonce) {
                    let _ = writer_half.write_all(b"{\"ok\":false}\n").await;
                    return;
                }
                let _ = writer_half.write_all(b"{\"ok\":true}\n").await;
                let _ = writer_half.shutdown().await;
                cb(handle, req.deep_link);
            });
        }
    });
}

#[cfg(windows)]
mod win32 {
    use std::ffi::c_void;

    pub const ERROR_ALREADY_EXISTS: u32 = 183;
    pub const SW_RESTORE: i32 = 9;
    pub const SW_SHOW: i32 = 5;

    #[link(name = "kernel32")]
    unsafe extern "system" {
        pub fn CreateMutexW(
            lpMutexAttributes: *mut c_void,
            bInitialOwner: i32,
            lpName: *const u16,
        ) -> *mut c_void;
        pub fn GetLastError() -> u32;
        pub fn CloseHandle(hObject: *mut c_void) -> i32;
        pub fn GetCurrentProcessId() -> u32;
    }

    #[link(name = "user32")]
    unsafe extern "system" {
        pub fn EnumWindows(
            lpEnumFunc: unsafe extern "system" fn(*mut c_void, isize) -> i32,
            lParam: isize,
        ) -> i32;
        pub fn GetWindowThreadProcessId(hWnd: *mut c_void, lpdwProcessId: *mut u32) -> u32;
        pub fn GetWindowTextW(hWnd: *mut c_void, lpString: *mut u16, nMaxCount: i32) -> i32;
        pub fn IsIconic(hWnd: *mut c_void) -> i32;
        pub fn ShowWindow(hWnd: *mut c_void, nCmdShow: i32) -> i32;
        pub fn SetForegroundWindow(hWnd: *mut c_void) -> i32;
    }
}

/// Attempts to acquire a named per-session OS mutex without blocking.
pub fn try_acquire_named_mutex(name: &str) -> Result<SingleInstanceLock, InstanceLockError> {
    #[cfg(windows)]
    {
        let wide: Vec<u16> = name.encode_utf16().chain(std::iter::once(0)).collect();
        let handle = unsafe { win32::CreateMutexW(std::ptr::null_mut(), 0, wide.as_ptr()) };
        if handle.is_null() {
            let err = unsafe { win32::GetLastError() };
            return Err(InstanceLockError::OsFailure(err));
        }
        let last_err = unsafe { win32::GetLastError() };
        if last_err == win32::ERROR_ALREADY_EXISTS {
            unsafe { win32::CloseHandle(handle) };
            return Err(InstanceLockError::AlreadyRunning);
        }
        Ok(SingleInstanceLock {
            handle: handle as isize,
        })
    }
    #[cfg(not(windows))]
    {
        let _ = name;
        Ok(SingleInstanceLock {})
    }
}

/// Attempts to bring an already-running XingShu Hub main window to the foreground.
pub fn focus_existing_hub_window() -> bool {
    #[cfg(windows)]
    {
        struct SearchCtx {
            self_pid: u32,
            found: *mut c_void,
        }

        unsafe extern "system" fn enum_cb(hwnd: *mut c_void, lparam: isize) -> i32 {
            let ctx = unsafe { &mut *(lparam as *mut SearchCtx) };
            let mut pid: u32 = 0;
            unsafe { win32::GetWindowThreadProcessId(hwnd, &mut pid) };
            if pid == 0 || pid == ctx.self_pid {
                return 1;
            }
            let mut buf = [0u16; 128];
            let len = unsafe { win32::GetWindowTextW(hwnd, buf.as_mut_ptr(), buf.len() as i32) };
            if len <= 0 {
                return 1;
            }
            let title = String::from_utf16_lossy(&buf[..len as usize]);
            if title == "星枢启动器" || title == "XingShu Launcher" || title == "XingShu Hub" {
                ctx.found = hwnd;
                return 0;
            }
            1
        }

        let mut ctx = SearchCtx {
            self_pid: unsafe { win32::GetCurrentProcessId() },
            found: std::ptr::null_mut(),
        };
        unsafe {
            win32::EnumWindows(enum_cb, (&mut ctx as *mut SearchCtx) as isize);
            if !ctx.found.is_null() {
                let cmd = if win32::IsIconic(ctx.found) != 0 {
                    win32::SW_RESTORE
                } else {
                    win32::SW_SHOW
                };
                win32::ShowWindow(ctx.found, cmd);
                win32::SetForegroundWindow(ctx.found);
                return true;
            }
        }
        false
    }
    #[cfg(not(windows))]
    {
        false
    }
}

/// Acquires the global XingShu Hub single-instance mutex.
/// Returns `Some(lock)` if this process is the primary instance, or `None` after
/// forwarding activation / `xingshu://` deep link (or focusing the existing window).
pub fn acquire_or_forward_existing(deep_link_uri: Option<&str>) -> Option<SingleInstanceLock> {
    match try_acquire_named_mutex(DEFAULT_INSTANCE_MUTEX_NAME) {
        Ok(lock) => Some(lock),
        Err(InstanceLockError::AlreadyRunning) => {
            if !try_forward_to_existing_instance(deep_link_uri) {
                let _ = focus_existing_hub_window();
            }
            None
        }
        Err(_) => {
            // Fail open on unexpected OS error; bridge auto-rebind watchdog still protects 25890.
            #[cfg(windows)]
            {
                Some(SingleInstanceLock { handle: 0 })
            }
            #[cfg(not(windows))]
            {
                Some(SingleInstanceLock {})
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::net::TcpListener;

    #[test]
    fn named_mutex_prevents_duplicate_and_releases_on_drop() {
        let unique = format!(
            "Local\\XingShuHub_UnitTest_Mutex_{}_{}",
            std::process::id(),
            uuid::Uuid::new_v4()
        );
        let first = try_acquire_named_mutex(&unique).expect("first lock should succeed");
        let second = try_acquire_named_mutex(&unique);
        assert_eq!(second.err(), Some(InstanceLockError::AlreadyRunning));

        drop(first);

        let third = try_acquire_named_mutex(&unique).expect("re-acquire after drop should succeed");
        drop(third);
    }

    #[test]
    fn loopback_ipc_validates_nonce_and_forwards_deep_link() {
        let dir = tempfile::tempdir().expect("tempdir");
        let disc = dir.path().join("instance-ipc.json");
        let listener = TcpListener::bind("127.0.0.1:0").expect("bind");
        let port = listener.local_addr().unwrap().port();
        let expected_nonce = "a1b2c3d4e5f60718293a4b5c6d7e8f90";
        write_ipc_discovery_file(&disc, port, expected_nonce);

        let server = std::thread::spawn(move || {
            let (stream, _) = listener.accept().expect("accept");
            let mut reader = BufReader::new(stream.try_clone().unwrap());
            let mut line = String::new();
            reader.read_line(&mut line).expect("read");
            let req: IpcActivateRequest = serde_json::from_str(line.trim()).expect("json");
            let mut writer = stream;
            let ok = req.action == "activate" && constant_time_eq(&req.nonce, expected_nonce);
            let resp = if ok { "{\"ok\":true}\n" } else { "{\"ok\":false}\n" };
            writer.write_all(resp.as_bytes()).unwrap();
            req.deep_link
        });

        let forwarded = forward_via_ipc_file(&disc, Some("xingshu://mod/hand-monitor"));
        assert!(forwarded);
        let received = server.join().unwrap();
        assert_eq!(received.as_deref(), Some("xingshu://mod/hand-monitor"));
    }
}
