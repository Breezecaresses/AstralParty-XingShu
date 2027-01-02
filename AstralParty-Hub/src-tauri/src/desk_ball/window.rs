//! The two windows on the desktop, and everything the ball has to ask Windows.
//!
//! They are shown, moved and hidden only through here. The window library takes the focus when it shows a window, and it
//! keeps a note of its own of what is visible, which would be wrong after the first time.

use std::{ffi::c_void, mem::size_of, path::{Path, PathBuf}, ptr::null_mut};

use tauri::{AppHandle, Manager, WebviewUrl, WebviewWindow, WebviewWindowBuilder};

use super::rules::{Area, Place, Point, Screen};
use crate::game_front::{self, win32::{self as front, Rect}};

/// A window by its handle. It may be used from every thread, and do nothing once the window is gone.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Handle(isize);

impl Handle {
    fn raw(self) -> front::Window {
        self.0 as front::Window
    }

    pub fn exists(self) -> bool {
        unsafe { user32::IsWindow(self.raw()) != 0 }
    }
}

#[derive(Debug)]
pub struct Window {
    pub page: WebviewWindow,
    pub handle: Handle,
}

/// Has to be called from a thread that may wait for the main one. The window stays hidden.
pub fn open(app: &AppHandle, label: &str, title: &str, takes_focus: bool) -> tauri::Result<Window> {
    let origin = app.get_webview_window("main").ok_or(tauri::Error::WindowNotFound)?.url()?.origin();
    let query = format!("window={label}");
    let page = WebviewWindowBuilder::new(app, label, WebviewUrl::App(format!("index.html?{query}").into()))
        .title(title)
        .inner_size(64.0, 64.0)
        // Without this Windows makes every window as wide as the smallest title bar.
        .min_inner_size(1.0, 1.0)
        .visible(false)
        .focused(false)
        .focusable(takes_focus)
        .decorations(false)
        .transparent(true)
        .shadow(false)
        .resizable(false)
        .maximizable(false)
        .minimizable(false)
        .skip_taskbar(true)
        .always_on_top(true)
        .disable_drag_drop_handler()
        .on_navigation(move |url| {
            url.origin() == origin && matches!(url.path(), "/" | "/index.html") && url.query() == Some(query.as_str())
        })
        .build()?;
    let handle = match page.hwnd() {
        Ok(hwnd) => Handle(hwnd.0 as isize),
        Err(error) => {
            let _ = page.destroy();
            return Err(error);
        }
    };
    dress(handle, takes_focus);
    Ok(Window { page, handle })
}

/// Not in the taskbar and not among the windows of Alt+Tab. A click on the ball leaves the focus where it is.
fn dress(window: Handle, takes_focus: bool) {
    use user32::*;
    let calm = if takes_focus { 0 } else { WS_EX_NOACTIVATE };
    unsafe {
        let style = GetWindowLongPtrW(window.raw(), GWL_EXSTYLE);
        SetWindowLongPtrW(window.raw(), GWL_EXSTYLE, (style | WS_EX_TOOLWINDOW | calm) & !WS_EX_APPWINDOW);
    }
}

/// Lets the mouse through to whatever is behind the window. It is a layered one from then on: that alone changes nothing,
/// and it does not blink when it goes back and forth.
pub fn let_through(window: Handle, on: bool) {
    use user32::*;
    unsafe {
        let style = GetWindowLongPtrW(window.raw(), GWL_EXSTYLE);
        let wanted = if on { style | WS_EX_TRANSPARENT | WS_EX_LAYERED } else { style & !WS_EX_TRANSPARENT };
        if wanted != style {
            SetWindowLongPtrW(window.raw(), GWL_EXSTYLE, wanted);
        }
    }
}

/// Shows it there without giving it the focus. Does nothing if it is there already.
pub fn show(window: Handle, place: Place) {
    use user32::*;
    let Place { x, y, width, height } = place;
    let there = |window: Handle| unsafe {
        let mut area = Rect::default();
        front::GetWindowRect(window.raw(), &mut area) != 0
            && (area.left, area.top, area.right - area.left, area.bottom - area.top) == (x, y, width, height)
    };
    let visible = unsafe { front::IsWindowVisible(window.raw()) != 0 };
    if visible && there(window) {
        return;
    }
    let (order, flags) = if visible {
        (null_mut(), SWP_NOACTIVATE | SWP_NOZORDER | SWP_NOOWNERZORDER)
    } else {
        (HWND_TOPMOST, SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_SHOWWINDOW)
    };
    unsafe { SetWindowPos(window.raw(), order, x, y, width, height, flags) };
    // On a screen with another scale the window library sizes it anew while it arrives there.
    if !there(window) {
        unsafe { SetWindowPos(window.raw(), null_mut(), x, y, width, height, SWP_NOACTIVATE | SWP_NOZORDER | SWP_NOOWNERZORDER) };
    }
}

pub fn hide(window: Handle) {
    use user32::*;
    unsafe {
        if front::IsWindowVisible(window.raw()) != 0 {
            SetWindowPos(window.raw(), null_mut(), 0, 0, 0, 0,
                SWP_NOACTIVATE | SWP_NOZORDER | SWP_NOOWNERZORDER | SWP_NOMOVE | SWP_NOSIZE | SWP_HIDEWINDOW);
        }
    }
}

/// Gives it the keyboard, from where it goes on to the page.
pub fn focus(window: Handle) {
    if foreground().is_some_and(|(now, _)| now == window) {
        return;
    }
    unsafe {
        // Only the process that got the last input may do this, and the click was one of the page's own process.
        front::nudge();
        front::SetForegroundWindow(window.raw());
    }
}

/// The window in front and its process. None while Windows is between two of them.
pub fn foreground() -> Option<(Handle, u32)> {
    let window = unsafe { front::GetForegroundWindow() };
    let pid = unsafe { game_front::pid_of(window) };
    (pid != 0).then_some((Handle(window as isize), pid))
}

/// The screen that this window has all to itself.
pub fn full(window: Handle, pid: u32, screens: &[Screen]) -> Option<Area> {
    if pid == std::process::id() {
        return None;
    }
    let mut area = Rect::default();
    let mut name = [0u16; 64];
    let (style, length) = unsafe {
        if front::GetWindowRect(window.raw(), &mut area) == 0 {
            return None;
        }
        (user32::GetWindowLongPtrW(window.raw(), user32::GWL_STYLE), front::GetClassNameW(window.raw(), name.as_mut_ptr(), name.len() as i32))
    };
    let class = String::from_utf16_lossy(&name[..(length.max(0) as usize).min(name.len())]);
    fills(&class, style, Area { left: area.left, top: area.top, right: area.right, bottom: area.bottom }, screens)
}

fn fills(class: &str, style: isize, area: Area, screens: &[Screen]) -> Option<Area> {
    use user32::{WS_CAPTION, WS_MAXIMIZE, WS_THICKFRAME};
    // The desktop itself, and what the shell lays over it for a moment: Alt+Tab, the overview of all windows, the start menu.
    const SHELL: [&str; 6] = ["Progman", "WorkerW", "XamlExplorerHostIslandWindow", "MultitaskingViewFrame", "ForegroundStaging", "Windows.UI.Core.CoreWindow"];
    // A maximised window is as large where there is no taskbar. It still has its title bar, or draws one of its own.
    let ordinary = [WS_CAPTION, WS_MAXIMIZE | WS_THICKFRAME].iter().any(|all| style & all == *all);
    if ordinary || SHELL.contains(&class) {
        return None;
    }
    screens.iter().map(|screen| screen.full)
        .find(|full| area.left <= full.left && area.top <= full.top && area.right >= full.right && area.bottom >= full.bottom)
}

pub fn window_of(pid: u32) -> Option<Handle> {
    game_front::main_window(pid).map(|window| Handle(window as isize))
}

/// Where it draws. A minimised window draws nowhere.
pub fn client(window: Handle, pid: u32) -> Option<Area> {
    unsafe {
        if game_front::pid_of(window.raw()) != pid || front::IsIconic(window.raw()) != 0 {
            return None;
        }
        let (mut area, mut corner) = (Rect::default(), user32::Corner::default());
        if user32::GetClientRect(window.raw(), &mut area) == 0 || user32::ClientToScreen(window.raw(), &mut corner) == 0 {
            return None;
        }
        (area.right > 0 && area.bottom > 0).then_some(Area {
            left: corner.x, top: corner.y, right: corner.x + area.right, bottom: corner.y + area.bottom,
        })
    }
}

pub fn screens() -> Vec<Screen> {
    use user32::*;

    unsafe extern "system" fn each(monitor: *mut c_void, _: *mut c_void, _: *mut Rect, all: isize) -> i32 {
        let all = unsafe { &mut *(all as *mut Vec<Screen>) };
        let mut info = MonitorInfo { size: size_of::<MonitorInfo>() as u32, ..Default::default() };
        if unsafe { GetMonitorInfoW(monitor, &mut info) } != 0 {
            let (mut x, mut y) = (0, 0);
            let known = unsafe { GetDpiForMonitor(monitor, MDT_EFFECTIVE_DPI, &mut x, &mut y) } == 0 && x > 0;
            let area = |r: &Rect| Area { left: r.left, top: r.top, right: r.right, bottom: r.bottom };
            all.push(Screen {
                full: area(&info.full),
                work: area(&info.work),
                scale: if known { f64::from(x) / 96.0 } else { 1.0 },
                main: info.flags & MONITORINFOF_PRIMARY != 0,
            });
        }
        1
    }

    let mut all: Vec<Screen> = Vec::new();
    unsafe { EnumDisplayMonitors(null_mut(), null_mut(), each, &mut all as *mut Vec<Screen> as isize) };
    all
}

pub fn cursor() -> Option<Point> {
    let mut at = user32::Corner::default();
    (unsafe { user32::GetCursorPos(&mut at) } != 0).then(|| Point { x: f64::from(at.x), y: f64::from(at.y) })
}

/// Whether the button people click with is down. For left-handed people that is the right one.
pub fn held() -> bool {
    use user32::*;
    unsafe {
        let button = if GetSystemMetrics(SM_SWAPBUTTON) != 0 { VK_RBUTTON } else { VK_LBUTTON };
        GetAsyncKeyState(button) < 0
    }
}

/// Windows is set to do without animations.
pub fn still() -> bool {
    use user32::*;
    let mut on = 1i32;
    unsafe { SystemParametersInfoW(SPI_GETCLIENTAREAANIMATION, 0, &mut on as *mut i32 as *mut c_void, 0) != 0 && on == 0 }
}

pub fn alive(pid: u32) -> bool {
    use kernel32::*;
    unsafe {
        let process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, 0, pid);
        if process.is_null() {
            return pid != 0 && GetLastError() == ERROR_ACCESS_DENIED;
        }
        let mut code = 0;
        let known = GetExitCodeProcess(process, &mut code) != 0;
        CloseHandle(process);
        !known || code == STILL_ACTIVE
    }
}

/// Whether this process is that program. None if Windows does not tell.
pub fn is_program(pid: u32, executable: &Path) -> Option<bool> {
    use kernel32::*;
    let mut name = [0u16; 1024];
    let mut length = name.len() as u32;
    unsafe {
        let process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, 0, pid);
        if process.is_null() {
            return None;
        }
        let known = QueryFullProcessImageNameW(process, 0, name.as_mut_ptr(), &mut length) != 0;
        CloseHandle(process);
        if !known {
            return None;
        }
    }
    let path = PathBuf::from(String::from_utf16_lossy(&name[..length as usize]));
    Some(same_file(&path, executable))
}

fn same_file(a: &Path, b: &Path) -> bool {
    let plain = |path: &Path| dunce::canonicalize(path).unwrap_or_else(|_| path.to_path_buf()).to_string_lossy().replace('/', "\\").to_lowercase();
    plain(a) == plain(b)
}

/// The process of that program. Only looks closer at those with its name, so that it costs little to ask often.
pub fn running(executable: &Path) -> Option<u32> {
    use kernel32::*;
    let wanted = executable.file_name()?.to_str()?;
    let mut found = None;
    unsafe {
        let all = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if all as isize == -1 {
            return None;
        }
        let mut entry = ProcessEntry { size: size_of::<ProcessEntry>() as u32, ..Default::default() };
        let mut more = Process32FirstW(all, &mut entry) != 0;
        while more && found.is_none() {
            let length = entry.name.iter().position(|&c| c == 0).unwrap_or(entry.name.len());
            if String::from_utf16_lossy(&entry.name[..length]).eq_ignore_ascii_case(wanted)
                // A game that Windows tells nothing about counts by its name.
                && is_program(entry.pid, executable).unwrap_or(true)
            {
                found = Some(entry.pid);
            }
            more = Process32NextW(all, &mut entry) != 0;
        }
        CloseHandle(all);
    }
    found
}

mod user32 {
    use super::front::{Rect, Window};
    use std::ffi::c_void;

    pub const GWL_STYLE: i32 = -16;
    pub const GWL_EXSTYLE: i32 = -20;
    /// The border is a part of it, so both bits have to be there.
    pub const WS_CAPTION: isize = 0xC0_0000;
    pub const WS_THICKFRAME: isize = 0x4_0000;
    pub const WS_MAXIMIZE: isize = 0x100_0000;
    pub const WS_EX_TRANSPARENT: isize = 0x20;
    pub const WS_EX_TOOLWINDOW: isize = 0x80;
    pub const WS_EX_APPWINDOW: isize = 0x4_0000;
    pub const WS_EX_LAYERED: isize = 0x8_0000;
    pub const WS_EX_NOACTIVATE: isize = 0x800_0000;
    pub const HWND_TOPMOST: Window = -1isize as Window;
    pub const SWP_NOSIZE: u32 = 0x1;
    pub const SWP_NOMOVE: u32 = 0x2;
    pub const SWP_NOZORDER: u32 = 0x4;
    pub const SWP_NOACTIVATE: u32 = 0x10;
    pub const SWP_SHOWWINDOW: u32 = 0x40;
    pub const SWP_HIDEWINDOW: u32 = 0x80;
    pub const SWP_NOOWNERZORDER: u32 = 0x200;
    pub const MONITORINFOF_PRIMARY: u32 = 1;
    pub const MDT_EFFECTIVE_DPI: i32 = 0;
    pub const SM_SWAPBUTTON: i32 = 23;
    pub const VK_LBUTTON: i32 = 1;
    pub const VK_RBUTTON: i32 = 2;
    pub const SPI_GETCLIENTAREAANIMATION: u32 = 0x1042;

    #[repr(C)]
    #[derive(Default)]
    pub struct Corner {
        pub x: i32,
        pub y: i32,
    }

    #[repr(C)]
    #[derive(Default)]
    pub struct MonitorInfo {
        pub size: u32,
        pub full: Rect,
        pub work: Rect,
        pub flags: u32,
    }

    pub type EachMonitor = unsafe extern "system" fn(*mut c_void, *mut c_void, *mut Rect, isize) -> i32;

    #[link(name = "user32")]
    unsafe extern "system" {
        pub fn IsWindow(window: Window) -> i32;
        pub fn GetWindowLongPtrW(window: Window, index: i32) -> isize;
        pub fn SetWindowLongPtrW(window: Window, index: i32, value: isize) -> isize;
        pub fn SetWindowPos(window: Window, after: Window, x: i32, y: i32, width: i32, height: i32, flags: u32) -> i32;
        pub fn GetClientRect(window: Window, area: *mut Rect) -> i32;
        pub fn ClientToScreen(window: Window, point: *mut Corner) -> i32;
        pub fn GetCursorPos(point: *mut Corner) -> i32;
        pub fn GetAsyncKeyState(key: i32) -> i16;
        pub fn GetSystemMetrics(index: i32) -> i32;
        pub fn SystemParametersInfoW(action: u32, param: u32, value: *mut c_void, flags: u32) -> i32;
        pub fn EnumDisplayMonitors(on: *mut c_void, clip: *mut Rect, each: EachMonitor, param: isize) -> i32;
        pub fn GetMonitorInfoW(monitor: *mut c_void, info: *mut MonitorInfo) -> i32;
    }

    #[link(name = "shcore")]
    unsafe extern "system" {
        pub fn GetDpiForMonitor(monitor: *mut c_void, kind: i32, x: *mut u32, y: *mut u32) -> i32;
    }
}

mod kernel32 {
    use std::ffi::c_void;

    pub const PROCESS_QUERY_LIMITED_INFORMATION: u32 = 0x1000;
    pub const ERROR_ACCESS_DENIED: u32 = 5;
    pub const STILL_ACTIVE: u32 = 259;
    pub const TH32CS_SNAPPROCESS: u32 = 2;

    #[repr(C)]
    pub struct ProcessEntry {
        pub size: u32,
        pub usage: u32,
        pub pid: u32,
        pub heap: usize,
        pub module: u32,
        pub threads: u32,
        pub parent: u32,
        pub priority: i32,
        pub flags: u32,
        pub name: [u16; 260],
    }

    impl Default for ProcessEntry {
        fn default() -> Self {
            Self { size: 0, usage: 0, pid: 0, heap: 0, module: 0, threads: 0, parent: 0, priority: 0, flags: 0, name: [0; 260] }
        }
    }

    #[link(name = "kernel32")]
    unsafe extern "system" {
        pub fn OpenProcess(access: u32, inherit: i32, pid: u32) -> *mut c_void;
        pub fn CloseHandle(handle: *mut c_void) -> i32;
        pub fn GetLastError() -> u32;
        pub fn GetExitCodeProcess(process: *mut c_void, code: *mut u32) -> i32;
        pub fn QueryFullProcessImageNameW(process: *mut c_void, flags: u32, name: *mut u16, length: *mut u32) -> i32;
        pub fn CreateToolhelp32Snapshot(flags: u32, pid: u32) -> *mut c_void;
        pub fn Process32FirstW(snapshot: *mut c_void, entry: *mut ProcessEntry) -> i32;
        pub fn Process32NextW(snapshot: *mut c_void, entry: *mut ProcessEntry) -> i32;
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[cfg(target_pointer_width = "64")]
    #[test]
    fn the_layouts_are_those_of_windows() {
        assert_eq!(size_of::<kernel32::ProcessEntry>(), 568);
        assert_eq!(size_of::<user32::MonitorInfo>(), 40);
    }

    #[test]
    fn this_process_is_found_and_a_made_up_one_is_not() {
        let own = std::env::current_exe().unwrap();
        let pid = std::process::id();
        assert!(alive(pid));
        assert_eq!(is_program(pid, &own), Some(true));
        assert_eq!(is_program(pid, Path::new("C:/Windows/notepad.exe")), Some(false));
        assert!(running(&own).is_some());
        assert_eq!(running(&own.with_file_name("no-such-game.exe")), None);
        assert!(!alive(0) && !alive(u32::MAX - 1));
        assert_eq!(window_of(u32::MAX), None);
    }

    #[test]
    fn a_process_that_has_ended_is_not_alive() {
        let mut child = std::process::Command::new("cmd").args(["/c", "exit"]).spawn().unwrap();
        child.wait().unwrap();
        // The handle is still held here, so the number cannot belong to anybody else yet.
        assert!(!alive(child.id()));
    }

    #[test]
    fn only_a_window_without_a_title_bar_has_the_screen_to_itself() {
        let area = |left, top, right, bottom| Area { left, top, right, bottom };
        let (main, side) = (area(0, 0, 1920, 1080), area(1920, 0, 4480, 1440));
        let screens = [main, side].map(|full| Screen { full, work: full, scale: 1.0, main: full == main });
        let of = |class: &str, style: isize, area: Area| fills(class, style, area, &screens);
        let game = 0x9400_0000u32 as isize;
        assert_eq!(of("UnityWndClass", game, main), Some(main));
        assert_eq!(of("Chrome_WidgetWin_1", 0x1607_0000 & !user32::WS_THICKFRAME, side), Some(side));
        assert_eq!(of("UnityWndClass", game, area(-1, -1, 1921, 1081)), Some(main));
        assert_eq!(of("UnityWndClass", game, area(0, 0, 1920, 1079)), None);
        // Maximised, with a title bar of Windows and with one of its own. With a border alone it is no ordinary window.
        assert_eq!(of("Notepad", 0x15CF_0000, area(-8, -8, 1928, 1088)), None);
        assert_eq!(of("Chrome_WidgetWin_1", 0x1507_0000, main), None);
        assert_eq!(of("Game", 0x1480_0000, main), Some(main));
        for shell in ["Progman", "WorkerW", "XamlExplorerHostIslandWindow"] {
            assert_eq!(of(shell, game, main), None, "{shell}");
        }
    }

    #[test]
    fn a_window_that_is_gone_does_no_harm() {
        let nothing = Handle(0);
        assert!(!nothing.exists());
        show(nothing, Place { x: 0, y: 0, width: 10, height: 10 });
        hide(nothing);
        let_through(nothing, true);
        assert_eq!(client(nothing, 1), None);
        assert_eq!(full(nothing, 1, &screens()), None);
    }
}
