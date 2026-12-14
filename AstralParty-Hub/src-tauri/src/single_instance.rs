//! OS-level single-instance guard for XingShu Hub on Windows.
//!
//! Prevents accidental dual launches from silently failing to bind the canonical
//! local bridge port (`127.0.0.1:25890`) and leaving the surviving launcher window
//! permanently disconnected from the running game.

#[cfg(windows)]
use std::ffi::c_void;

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

#[cfg(windows)]
impl Drop for SingleInstanceLock {
    fn drop(&mut self) {
        if self.handle != 0 && self.handle != -1 {
            unsafe {
                win32::CloseHandle(self.handle as *mut c_void);
            }
            self.handle = 0;
        }
    }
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
/// focusing the already-running instance.
pub fn acquire_or_focus_existing() -> Option<SingleInstanceLock> {
    match try_acquire_named_mutex(DEFAULT_INSTANCE_MUTEX_NAME) {
        Ok(lock) => Some(lock),
        Err(InstanceLockError::AlreadyRunning) => {
            let _ = focus_existing_hub_window();
            None
        }
        Err(_) => {
            // Fail open on unexpected OS error; bridge auto-rebind watchdog still protects 25890.
            None.or_else(|| {
                #[cfg(windows)]
                {
                    Some(SingleInstanceLock { handle: 0 })
                }
                #[cfg(not(windows))]
                {
                    Some(SingleInstanceLock {})
                }
            })
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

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
}
