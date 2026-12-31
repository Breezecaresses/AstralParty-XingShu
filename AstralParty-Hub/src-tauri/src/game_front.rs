//! Brings the window of a connected game to the front, when the runtime in that game asks for it.
//!
//! The runtime cannot do this itself: hot-update code has no way to call user32. The bridge only ever passes the
//! process id it verified for that connection, so a game can bring up its own window and nothing else.

use serde::Serialize;

pub const REQUEST: &str = "GAME_FRONT_REQUEST";
pub const RESULT: &str = "GAME_FRONT_RESULT";
/// Told in HELLO_ACK, so the game can say that the launcher is too old instead of waiting for an answer.
pub const CAPABILITY: &str = "game_front";

#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize)]
#[serde(rename_all = "snake_case")]
pub enum Outcome {
    /// It was in front before anything was done.
    Already,
    Front,
    /// Windows refused, which it may do for a full screen or an elevated program. The taskbar button flashes instead.
    Flashing,
    NoWindow,
}

#[cfg(windows)]
pub fn bring(pid: u32) -> Outcome {
    use win32::*;
    if pid == 0 {
        return Outcome::NoWindow;
    }
    let Some(window) = main_window(pid) else { return Outcome::NoWindow };
    let was_iconic = unsafe { IsIconic(window) != 0 };
    unsafe {
        if !was_iconic && pid_of(GetForegroundWindow()) == pid {
            return Outcome::Already;
        }
        // Async: a game that is loading does not answer for seconds, and this must not wait for it.
        if was_iconic {
            ShowWindowAsync(window, SW_RESTORE);
        }
        // Only the process that got the last input may set the foreground window. A mouse event that neither moves
        // nor clicks counts as input and does nothing else.
        let nothing = Input { kind: INPUT_MOUSE, mouse: MouseInput::default() };
        SendInput(1, &nothing, std::mem::size_of::<Input>() as i32);
        SetForegroundWindow(window);
    }
    // The switch happens on the threads of the two windows; when restoring from minimized, re-try once un-minimized.
    let mut retried_after_restore = !was_iconic;
    for _ in 0..10 {
        std::thread::sleep(std::time::Duration::from_millis(30));
        unsafe {
            if pid_of(GetForegroundWindow()) == pid && IsIconic(window) == 0 {
                return Outcome::Front;
            }
            if !retried_after_restore && pid_of(window) == pid && IsIconic(window) == 0 {
                retried_after_restore = true;
                let nothing = Input { kind: INPUT_MOUSE, mouse: MouseInput::default() };
                SendInput(1, &nothing, std::mem::size_of::<Input>() as i32);
                SetForegroundWindow(window);
                if pid_of(GetForegroundWindow()) == pid {
                    return Outcome::Front;
                }
            }
        }
    }
    if unsafe { pid_of(window) } != pid {
        return Outcome::NoWindow;
    }
    let flash = FlashInfo {
        size: std::mem::size_of::<FlashInfo>() as u32,
        window,
        flags: FLASHW_ALL | FLASHW_TIMERNOFG,
        count: 0,
        timeout: 0,
    };
    unsafe { FlashWindowEx(&flash) };
    Outcome::Flashing
}

#[cfg(not(windows))]
pub fn bring(_pid: u32) -> Outcome {
    Outcome::NoWindow
}

/// Of the visible windows without an owner, the one Unity draws in; else the largest one.
#[cfg(windows)]
fn main_window(pid: u32) -> Option<win32::Window> {
    use win32::*;
    if pid == 0 {
        return None;
    }

    struct Search {
        pid: u32,
        best: Window,
        score: i64,
    }

    unsafe extern "system" fn each(window: Window, search: isize) -> i32 {
        let search = unsafe { &mut *(search as *mut Search) };
        unsafe {
            if pid_of(window) != search.pid || IsWindowVisible(window) == 0 || !GetWindow(window, GW_OWNER).is_null() {
                return 1;
            }
            let mut name = [0u16; 64];
            let length = (GetClassNameW(window, name.as_mut_ptr(), name.len() as i32).max(0) as usize).min(name.len());
            let mut area = Rect::default();
            GetWindowRect(window, &mut area);
            let width = (i64::from(area.right) - i64::from(area.left)).clamp(0, i64::from(i32::MAX)) as i32;
            let height = (i64::from(area.bottom) - i64::from(area.top)).clamp(0, i64::from(i32::MAX)) as i32;
            let score = score(&String::from_utf16_lossy(&name[..length]), width, height);
            if score > search.score {
                search.best = window;
                search.score = score;
            }
        }
        1
    }

    let mut search = Search { pid, best: std::ptr::null_mut(), score: -1 };
    unsafe { EnumWindows(each, &mut search as *mut Search as isize) };
    (!search.best.is_null()).then_some(search.best)
}

#[cfg(any(windows, test))]
fn score(class: &str, width: i32, height: i32) -> i64 {
    // A minimised window is as small as its caption, so the class has to weigh more than any size.
    let unity = if class == "UnityWndClass" { 1i64 << 40 } else { 0 };
    unity + i64::from(width.max(0)) * i64::from(height.max(0))
}

#[cfg(windows)]
unsafe fn pid_of(window: win32::Window) -> u32 {
    let mut pid = 0;
    if !window.is_null() {
        unsafe { win32::GetWindowThreadProcessId(window, &mut pid) };
    }
    pid
}

#[cfg(windows)]
mod win32 {
    use std::ffi::c_void;

    pub type Window = *mut c_void;

    pub const SW_RESTORE: i32 = 9;
    pub const GW_OWNER: u32 = 4;
    pub const INPUT_MOUSE: u32 = 0;
    pub const FLASHW_ALL: u32 = 3;
    pub const FLASHW_TIMERNOFG: u32 = 12;

    #[repr(C)]
    #[derive(Default)]
    pub struct Rect {
        pub left: i32,
        pub top: i32,
        pub right: i32,
        pub bottom: i32,
    }

    #[repr(C)]
    #[derive(Default)]
    pub struct MouseInput {
        pub dx: i32,
        pub dy: i32,
        pub data: u32,
        pub flags: u32,
        pub time: u32,
        pub extra: usize,
    }

    /// INPUT is a union, and the mouse part is its largest one.
    #[repr(C)]
    pub struct Input {
        pub kind: u32,
        pub mouse: MouseInput,
    }

    #[repr(C)]
    pub struct FlashInfo {
        pub size: u32,
        pub window: Window,
        pub flags: u32,
        pub count: u32,
        pub timeout: u32,
    }

    #[link(name = "user32")]
    unsafe extern "system" {
        pub fn EnumWindows(each: unsafe extern "system" fn(Window, isize) -> i32, param: isize) -> i32;
        pub fn GetWindowThreadProcessId(window: Window, pid: *mut u32) -> u32;
        pub fn GetClassNameW(window: Window, name: *mut u16, most: i32) -> i32;
        pub fn GetWindowRect(window: Window, area: *mut Rect) -> i32;
        pub fn GetWindow(window: Window, which: u32) -> Window;
        pub fn IsWindowVisible(window: Window) -> i32;
        pub fn IsIconic(window: Window) -> i32;
        pub fn ShowWindowAsync(window: Window, command: i32) -> i32;
        pub fn GetForegroundWindow() -> Window;
        pub fn SetForegroundWindow(window: Window) -> i32;
        pub fn SendInput(count: u32, inputs: *const Input, size: i32) -> u32;
        pub fn FlashWindowEx(info: *const FlashInfo) -> i32;
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_minimised_game_window_wins_over_a_large_helper() {
        assert!(score("UnityWndClass", 160, 28) > score("ConsoleWindowClass", 3840, 2160));
        assert!(score("Other", 800, 600) > score("Other", 1, 1));
        assert!(score("Other", -5, 600) >= 0);
    }

    #[cfg(windows)]
    #[test]
    fn a_process_without_a_window_is_left_alone() {
        assert_eq!(bring(u32::MAX), Outcome::NoWindow);
    }

    #[cfg(all(windows, target_pointer_width = "64"))]
    #[test]
    fn the_layouts_are_those_of_windows() {
        assert_eq!(std::mem::size_of::<win32::Input>(), 40);
        assert_eq!(std::mem::size_of::<win32::FlashInfo>(), 32);
    }

    #[test]
    fn the_outcome_is_told_in_the_words_the_game_knows() {
        let told = [Outcome::Already, Outcome::Front, Outcome::Flashing, Outcome::NoWindow]
            .map(|o| serde_json::to_value(o).unwrap());
        assert_eq!(told, ["already", "front", "flashing", "no_window"]);
    }
}
