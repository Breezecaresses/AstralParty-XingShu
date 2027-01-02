//! The system component of the speed-up: a `version.dll` beside the game.
//!
//! Windows loads it together with the game, since the player of Unity uses that library. Every call meant for the
//! real one is passed on. Until the plugin of XingShu asks for a speed, nothing else happens.
//!
//! Then only the engine and the code of the game are told another time: the entries for the clocks in the import
//! tables of `MODULES` are pointed here. No code is rewritten, nothing outside of this process is touched, and the
//! sound, the videos, the network and the drivers keep the real clocks.
//!
//! The plugin cannot call native code, so both talk through two small files in a folder of their own, see
//! `XingShuNativeSpeedAdapter.cs`. Built by `AstralParty-Hub/src-tauri/build.rs`, tested by `tools/test_system_clock.py`.

#![allow(non_snake_case)]

use std::{
    ffi::{CStr, OsString, c_char, c_void},
    fs,
    os::windows::ffi::{OsStrExt, OsStringExt},
    path::{Path, PathBuf},
    sync::{
        OnceLock,
        atomic::{AtomicBool, AtomicI64, AtomicU64, AtomicUsize, Ordering::*},
    },
    time::Duration,
};

type Handle = *mut c_void;

#[link(name = "kernel32")]
unsafe extern "system" {
    fn GetModuleHandleW(name: *const u16) -> Handle;
    fn GetModuleFileNameW(module: Handle, buffer: *mut u16, size: u32) -> u32;
    fn LoadLibraryW(path: *const u16) -> Handle;
    fn GetProcAddress(module: Handle, name: *const c_char) -> *const c_void;
    fn GetSystemDirectoryW(buffer: *mut u16, size: u32) -> u32;
    fn VirtualProtect(address: *mut c_void, size: usize, protect: u32, before: *mut u32) -> i32;
    fn CreateThread(security: *const c_void, stack: usize, start: extern "system" fn(*mut c_void) -> u32, with: *mut c_void, flags: u32, id: *mut u32) -> Handle;
    fn CloseHandle(handle: Handle) -> i32;
    fn OpenProcess(access: u32, inherit: i32, id: u32) -> Handle;
    fn GetLastError() -> u32;
    fn FindFirstChangeNotificationW(path: *const u16, deep: i32, filter: u32) -> Handle;
    fn FindNextChangeNotification(handle: Handle) -> i32;
    fn FindCloseChangeNotification(handle: Handle) -> i32;
    fn WaitForSingleObject(handle: Handle, milliseconds: u32) -> u32;
    fn QueryPerformanceCounter(ticks: *mut i64) -> i32;
    fn GetTickCount64() -> u64;
}

/// The launcher recognises any build of this component by these words.
#[used]
#[unsafe(no_mangle)]
pub static XINGSHU_SYSTEM_CLOCK: [u8; 23] = *b"XINGSHU-SYSTEM-CLOCK/1\n";

fn wide(text: impl AsRef<std::ffi::OsStr>) -> Vec<u16> {
    text.as_ref().encode_wide().chain([0]).collect()
}

// ── The real version.dll ────────────────────────────────────────────────────

const NAMES: [&CStr; 17] = [
    c"GetFileVersionInfoA", c"GetFileVersionInfoByHandle", c"GetFileVersionInfoExA", c"GetFileVersionInfoExW",
    c"GetFileVersionInfoSizeA", c"GetFileVersionInfoSizeExA", c"GetFileVersionInfoSizeExW", c"GetFileVersionInfoSizeW",
    c"GetFileVersionInfoW", c"VerFindFileA", c"VerFindFileW", c"VerInstallFileA", c"VerInstallFileW",
    c"VerLanguageNameA", c"VerLanguageNameW", c"VerQueryValueA", c"VerQueryValueW",
];

static REAL: OnceLock<[usize; NAMES.len()]> = OnceLock::new();

/// Looked up at the first call, not while the game is still being loaded.
fn real(which: usize) -> usize {
    REAL.get_or_init(|| unsafe {
        let mut folder = [0u16; 512];
        let length = GetSystemDirectoryW(folder.as_mut_ptr(), folder.len() as u32) as usize;
        let mut found = [0; NAMES.len()];
        if length == 0 || length >= folder.len() {
            return found;
        }
        // With its whole path, or Windows hands out this one again.
        let library = LoadLibraryW(wide(PathBuf::from(OsString::from_wide(&folder[..length])).join("version.dll")).as_ptr());
        if !library.is_null() {
            for (address, name) in found.iter_mut().zip(NAMES) {
                *address = GetProcAddress(library, name.as_ptr()) as usize;
            }
        }
        found
    })[which]
}

/// Whatever the types are, on 64 bit each argument takes one place and the answer comes back in one register.
macro_rules! pass_on {
    ($($which:literal $name:ident($($each:ident),*);)*) => {$(
        #[unsafe(no_mangle)]
        pub extern "system" fn $name($($each: usize),*) -> usize {
            match real($which) {
                0 => 0,
                address => unsafe {
                    std::mem::transmute::<usize, extern "system" fn($(pass_on!(@ $each)),*) -> usize>(address)($($each),*)
                },
            }
        }
    )*};
    (@ $each:ident) => { usize };
}

pass_on! {
    0 GetFileVersionInfoA(a, b, c, d);
    1 GetFileVersionInfoByHandle(a, b, c, d);
    2 GetFileVersionInfoExA(a, b, c, d, e);
    3 GetFileVersionInfoExW(a, b, c, d, e);
    4 GetFileVersionInfoSizeA(a, b);
    5 GetFileVersionInfoSizeExA(a, b, c);
    6 GetFileVersionInfoSizeExW(a, b, c);
    7 GetFileVersionInfoSizeW(a, b);
    8 GetFileVersionInfoW(a, b, c, d);
    9 VerFindFileA(a, b, c, d, e, f, g, h);
    10 VerFindFileW(a, b, c, d, e, f, g, h);
    11 VerInstallFileA(a, b, c, d, e, f, g, h);
    12 VerInstallFileW(a, b, c, d, e, f, g, h);
    13 VerLanguageNameA(a, b, c);
    14 VerLanguageNameW(a, b, c);
    15 VerQueryValueA(a, b, c, d);
    16 VerQueryValueW(a, b, c, d);
}

// ── Clocks ──────────────────────────────────────────────────────────────────

/// A clock that goes on from where it was whenever its speed changes, so time never jumps and never runs back.
struct Clock {
    /// Odd while the other three are being changed. Clocks are asked thousands of times in a frame, so nobody waits for a lock.
    turn: AtomicUsize,
    real: AtomicI64,
    told: AtomicI64,
    speed: AtomicU64,
}

impl Clock {
    const fn new() -> Self {
        // Bits of 1.0.
        Self { turn: AtomicUsize::new(0), real: AtomicI64::new(0), told: AtomicI64::new(0), speed: AtomicU64::new(0x3ff0_0000_0000_0000) }
    }

    fn at(&self, now: i64) -> i64 {
        let (real, told, speed) = (self.real.load(Relaxed), self.told.load(Relaxed), f64::from_bits(self.speed.load(Relaxed)));
        let passed = now.wrapping_sub(real);
        told.wrapping_add(if speed == 1.0 { passed } else { (passed as f64 * speed) as i64 })
    }

    fn tell(&self, now: impl Fn() -> i64) -> i64 {
        for tries in 1u32.. {
            let turn = self.turn.load(Acquire);
            if turn & 1 == 0 {
                let told = self.at(now());
                std::sync::atomic::fence(Acquire);
                if self.turn.load(Relaxed) == turn {
                    return told;
                }
            }
            // The other thread may have been put aside in the middle of it.
            if tries % 256 == 0 { std::thread::yield_now() } else { std::hint::spin_loop() }
        }
        now()
    }

    /// Only ever called by the one thread that listens to the plugin.
    fn run_at(&self, speed: f64, now: impl Fn() -> i64) {
        if f64::from_bits(self.speed.load(Relaxed)) == speed {
            return;
        }
        self.turn.fetch_add(1, AcqRel);
        std::sync::atomic::fence(SeqCst);
        let real = now();
        let told = self.at(real);
        self.real.store(real, Relaxed);
        self.told.store(told, Relaxed);
        self.speed.store(speed.to_bits(), Relaxed);
        self.turn.fetch_add(1, Release);
    }
}

static COUNTER: Clock = Clock::new();
static TICKS: Clock = Clock::new();
static MEDIA: Clock = Clock::new();
static REAL_MEDIA: AtomicUsize = AtomicUsize::new(0);

fn counter() -> i64 {
    let mut ticks = 0;
    unsafe { QueryPerformanceCounter(&mut ticks) };
    ticks
}

fn ticks() -> i64 {
    unsafe { GetTickCount64() as i64 }
}

fn media() -> i64 {
    match REAL_MEDIA.load(Acquire) {
        // Both count milliseconds since the computer was started.
        0 => ticks(),
        // It starts again at zero after seven weeks, which the other one does not.
        address => unsafe {
            let (now, long) = (std::mem::transmute::<usize, extern "system" fn() -> u32>(address)(), ticks());
            long + now.wrapping_sub(long as u32) as i32 as i64
        },
    }
}

extern "system" fn told_counter(out: *mut i64) -> i32 {
    if out.is_null() {
        return unsafe { QueryPerformanceCounter(out) };
    }
    unsafe { *out = COUNTER.tell(counter) };
    1
}

extern "system" fn told_ticks64() -> u64 {
    TICKS.tell(ticks) as u64
}

extern "system" fn told_ticks() -> u32 {
    TICKS.tell(ticks) as u32
}

extern "system" fn told_media() -> u32 {
    MEDIA.tell(media) as u32
}

fn run_at(speed: f64) {
    COUNTER.run_at(speed, counter);
    TICKS.run_at(speed, ticks);
    MEDIA.run_at(speed, media);
}

// ── Import tables ───────────────────────────────────────────────────────────

const MODULES: [&str; 3] = ["UnityPlayer.dll", "GameAssembly.dll", "baselib.dll"];
const UNITY_PLAYER_WIDE: [u16; 16] = [
    b'U' as u16, b'n' as u16, b'i' as u16, b't' as u16, b'y' as u16, b'P' as u16, b'l' as u16, b'a' as u16,
    b'y' as u16, b'e' as u16, b'r' as u16, b'.' as u16, b'd' as u16, b'l' as u16, b'l' as u16, 0,
];
static DONE: [AtomicBool; MODULES.len()] = [const { AtomicBool::new(false) }; MODULES.len()];
static HOST_DONE: AtomicBool = AtomicBool::new(false);
static STARTED: AtomicBool = AtomicBool::new(false);

unsafe fn read<T: Copy>(base: *const u8, at: u32) -> T {
    unsafe { base.add(at as usize).cast::<T>().read_unaligned() }
}

/// Points the clocks that one loaded module has imported to the ones above. Says how many there were.
unsafe fn redirect(base: *mut u8) -> usize {
    unsafe {
        let head = read::<u32>(base, 0x3c);
        // Import directory of a 64 bit image.
        let mut entry = read::<u32>(base, head + 24 + 112 + 8);
        let mut found = 0;
        if entry == 0 || read::<u16>(base, head + 24) != 0x20b {
            return 0;
        }
        loop {
            let (names, slots) = (read::<u32>(base, entry), read::<u32>(base, entry + 16));
            if slots == 0 {
                return found;
            }
            entry += 20;
            if names == 0 {
                continue;
            }
            for i in 0.. {
                let name = read::<u64>(base, names + i * 8);
                if name == 0 {
                    break;
                }
                // Imported by number.
                if name >> 63 != 0 {
                    continue;
                }
                let slot = base.add((slots + i * 8) as usize).cast::<usize>();
                let ours = match CStr::from_ptr(base.add(name as usize + 2).cast()).to_bytes() {
                    b"QueryPerformanceCounter" => told_counter as *const () as usize,
                    b"GetTickCount64" => told_ticks64 as *const () as usize,
                    b"GetTickCount" => told_ticks as *const () as usize,
                    b"timeGetTime" => {
                        // The first one stays, so there is a single real clock for all modules.
                        let _ = REAL_MEDIA.compare_exchange(0, slot.read(), AcqRel, Acquire);
                        told_media as *const () as usize
                    }
                    _ => continue,
                };
                let mut before = 0;
                if VirtualProtect(slot.cast(), 8, 4 /* PAGE_READWRITE */, &mut before) == 0 {
                    continue;
                }
                (*slot.cast::<AtomicUsize>()).store(ours, Release);
                VirtualProtect(slot.cast(), 8, before, &mut before);
                found += 1;
            }
        }
    }
}

/// Without the engine there is nothing to speed up.
fn redirect_all() -> bool {
    for (name, done) in MODULES.iter().zip(&DONE) {
        if !done.load(Relaxed) {
            let base = unsafe { GetModuleHandleW(wide(name).as_ptr()) };
            if !base.is_null() {
                done.store(unsafe { redirect(base.cast()) } > 0, Relaxed);
            }
        }
    }
    if DONE[0].load(Relaxed) && !HOST_DONE.load(Relaxed) {
        // Also redirect the main game executable once the engine is loaded.
        let host = unsafe { GetModuleHandleW(std::ptr::null()) };
        if !host.is_null() {
            unsafe { redirect(host.cast()) };
            HOST_DONE.store(true, Relaxed);
        }
    }
    DONE[0].load(Relaxed)
}

// ── What the plugin says ────────────────────────────────────────────────────

const COMMAND: &[u8; 4] = b"APXS";
const STATUS: &[u8; 4] = b"APXR";
const VERSION: u32 = 1;
const ENABLED: u32 = 1;
const RESET: u32 = 2;
const SHUTDOWN: u32 = 4;
const SLOWEST: f32 = 0.25;
const FASTEST: f32 = 100.0;
/// The first four are what every component has to do. The fifth: only the game is faster, and up to `FASTEST`.
const CAPABILITIES: u32 = 0x1f;

const TOO_SHORT: i32 = -1;
const NOT_OURS: i32 = -2;
const OTHER_VERSION: i32 = -3;
const BAD_SPEED: i32 = -4;
const NO_ENGINE: i32 = -5;

struct Talk {
    folder: PathBuf,
    heard: u64,
    flags: u32,
    configured: f32,
    effective: f32,
    error: i32,
    written: Vec<u8>,
}

impl Talk {
    fn begin() -> Option<Self> {
        let all = std::env::temp_dir().join("XingShuNativeSpeed");
        let folder = all.join(std::process::id().to_string());
        fs::create_dir_all(&folder).ok()?;
        forget_old(&all);
        // From an earlier game that happened to have the same number.
        for name in ["command.bin", "command.tmp", "status.bin"] {
            let _ = fs::remove_file(folder.join(name));
        }
        let mut talk = Self { folder, heard: 0, flags: 0, configured: 1.0, effective: 1.0, error: 0, written: Vec::new() };
        talk.answer();
        Some(talk)
    }

    fn answer(&mut self) {
        let mut out = Vec::with_capacity(40);
        out.extend(STATUS);
        out.extend(VERSION.to_le_bytes());
        out.extend(self.heard.to_le_bytes());
        out.extend(self.flags.to_le_bytes());
        out.extend(self.configured.to_le_bytes());
        out.extend(self.effective.to_le_bytes());
        out.extend(self.error.to_le_bytes());
        out.extend(CAPABILITIES.to_le_bytes());
        out.extend(1u32.to_le_bytes());
        if out == self.written {
            return;
        }
        let (new, status) = (self.folder.join("status.tmp"), self.folder.join("status.bin"));
        // Somebody may be reading it just now.
        for _ in 0..20 {
            if fs::write(&new, &out).is_ok() && fs::rename(&new, &status).is_ok() {
                self.written = out;
                return;
            }
            std::thread::sleep(Duration::from_millis(5));
        }
    }

    /// The plugin writes over the file in place, so half of it may be there for a moment.
    fn listen(&mut self) -> bool {
        let mut problem = 0;
        for _ in 0..10 {
            match fs::read(self.folder.join("command.bin")).map(|raw| parse(&raw)) {
                Ok(Ok((heard, flags, speed))) if heard > self.heard => {
                    self.heard = heard;
                    self.follow(flags, speed);
                    self.answer();
                    return flags & SHUTDOWN == 0;
                }
                Ok(Err(code)) => problem = code,
                _ => problem = 0,
            }
            std::thread::sleep(Duration::from_millis(4));
        }
        if problem != 0 {
            self.error = problem;
            self.answer();
        }
        true
    }

    /// Whatever cannot be followed leaves the game at its own speed.
    fn follow(&mut self, flags: u32, speed: f32) {
        self.error = 0;
        self.flags = 0;
        self.effective = 1.0;
        if flags & (RESET | SHUTDOWN) != 0 {
            self.configured = 1.0;
        } else if !(SLOWEST..=FASTEST).contains(&speed) {
            self.error = BAD_SPEED;
        } else {
            self.configured = speed;
            if flags & ENABLED != 0 {
                if redirect_all() {
                    self.flags = ENABLED;
                    self.effective = speed;
                } else {
                    self.error = NO_ENGINE;
                }
            }
        }
        run_at(self.effective as f64);
    }
}

fn parse(raw: &[u8]) -> Result<(u64, u32, f32), i32> {
    let four = |at: usize| raw.get(at..at + 4).and_then(|part| part.try_into().ok()).map(u32::from_le_bytes).ok_or(TOO_SHORT);
    let (kind, version, low, high, flags, speed) = (raw.get(..4).ok_or(TOO_SHORT)?, four(4)?, four(8)?, four(12)?, four(16)?, four(20)?);
    if kind != COMMAND {
        return Err(NOT_OURS);
    }
    if version != VERSION {
        return Err(OTHER_VERSION);
    }
    Ok(((high as u64) << 32 | low as u64, flags, f32::from_bits(speed)))
}

/// Folders of games that are not running any more. Only the files that belong there are taken away.
fn forget_old(all: &Path) {
    for entry in fs::read_dir(all).into_iter().flatten().flatten() {
        let Some(id) = entry.file_name().to_str().and_then(|name| name.parse::<u32>().ok()) else { continue };
        const INVALID_PARAMETER: u32 = 87;
        let process = unsafe { OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, 0, id) };
        if !process.is_null() {
            unsafe { CloseHandle(process) };
        } else if unsafe { GetLastError() } == INVALID_PARAMETER {
            for name in ["command.bin", "command.tmp", "status.bin", "status.tmp"] {
                let _ = fs::remove_file(entry.path().join(name));
            }
            let _ = fs::remove_dir(entry.path());
        }
    }
}

fn is_crash_handler() -> bool {
    let mut path = [0u16; 512];
    let length = unsafe { GetModuleFileNameW(std::ptr::null_mut(), path.as_mut_ptr(), path.len() as u32) } as usize;
    if length == 0 || length >= path.len() {
        return false;
    }
    let name = PathBuf::from(OsString::from_wide(&path[..length]))
        .file_name()
        .map(|part| part.to_string_lossy().to_ascii_lowercase())
        .unwrap_or_default();
    name.starts_with("unitycrashhandler")
}

/// Wait briefly for `UnityPlayer.dll` when the host executable loads `version.dll` first.
fn wait_for_engine() -> bool {
    if is_crash_handler() {
        return false;
    }
    for _ in 0..100 {
        if unsafe { !GetModuleHandleW(UNITY_PLAYER_WIDE.as_ptr()).is_null() } {
            return true;
        }
        std::thread::sleep(Duration::from_millis(50));
    }
    false
}

extern "system" fn work(_: *mut c_void) -> u32 {
    let _ = std::panic::catch_unwind(|| {
        if !wait_for_engine() {
            return;
        }
        let Some(mut talk) = Talk::begin() else { return };
        // Names, sizes and writes. If there is no watching here, looking again now and then has to do.
        let watch = unsafe { FindFirstChangeNotificationW(wide(&talk.folder).as_ptr(), 0, 1 | 8 | 16) };
        let watched = !watch.is_null() && watch as isize != -1;
        while talk.listen() {
            if watched {
                unsafe {
                    WaitForSingleObject(watch, 1000);
                    FindNextChangeNotification(watch);
                }
            } else {
                std::thread::sleep(Duration::from_millis(50));
            }
        }
        if watched {
            unsafe { FindCloseChangeNotification(watch) };
        }
    });
    0
}

#[unsafe(no_mangle)]
pub extern "system" fn DllMain(_: Handle, reason: u32, _: *mut c_void) -> i32 {
    // Keep DllMain allocation-free under the Windows loader lock; the worker thread verifies UnityPlayer.dll
    // and skips helper executables such as UnityCrashHandler*.
    if reason == 1 && !STARTED.swap(true, AcqRel) {
        let thread = unsafe { CreateThread(std::ptr::null(), 0, work, std::ptr::null_mut(), 0, std::ptr::null_mut()) };
        if !thread.is_null() {
            unsafe { CloseHandle(thread) };
        } else {
            STARTED.store(false, Release);
        }
    }
    1
}
