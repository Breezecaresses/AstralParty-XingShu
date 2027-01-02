//! Stands in for the game in the tests. Does what it is told on its input, line by line.
use std::{ffi::c_void, io::BufRead, os::windows::ffi::OsStrExt, sync::atomic::{AtomicBool, AtomicI64, AtomicU64, Ordering::*}, time::{Duration, SystemTime}};

#[link(name = "UnityPlayer.dll")]
unsafe extern "system" {
    fn clocks(out: &mut [i64; 4]);
    fn counter() -> i64;
    fn version_of(file: *const u16) -> u32;
}
#[link(name = "kernel32")]
unsafe extern "system" {
    fn QueryPerformanceCounter(ticks: *mut i64) -> i32;
    fn QueryPerformanceFrequency(ticks: *mut i64) -> i32;
    fn LoadLibraryW(path: *const u16) -> *mut c_void;
    fn GetProcAddress(module: *mut c_void, name: *const u8) -> *const c_void;
}

fn wide(text: &str) -> Vec<u16> {
    std::ffi::OsStr::new(text).encode_wide().chain([0]).collect()
}

fn own() -> i64 {
    let mut ticks = 0;
    unsafe { QueryPerformanceCounter(&mut ticks) };
    ticks
}

fn main() {
    let mut frequency = 0;
    unsafe { QueryPerformanceFrequency(&mut frequency) };
    let mut code: Option<extern "system" fn(&mut [i64; 4])> = None;
    println!("ready {}", std::process::id());
    for line in std::io::stdin().lock().lines().map_while(Result::ok) {
        let mut words = line.split_whitespace();
        match (words.next(), words.next()) {
            // Loaded long after the engine, as in the game.
            (Some("load"), Some(name)) => {
                let library = unsafe { LoadLibraryW(wide(name).as_ptr()) };
                let address = unsafe { GetProcAddress(library, c"clocks".as_ptr().cast()) };
                code = (!address.is_null()).then(|| unsafe { std::mem::transmute(address) });
                println!("{}", code.is_some());
            }
            (Some("version"), Some(name)) => println!("{}", unsafe { version_of(wide(name).as_ptr()) }),
            // Seconds that went by on the clocks of the engine, of the code of the game, of this program and of the wall.
            (Some("wait"), Some(milliseconds)) => {
                let look = || {
                    let (mut engine, mut late) = ([0; 4], [0; 4]);
                    unsafe { clocks(&mut engine) };
                    if let Some(code) = code {
                        code(&mut late);
                    }
                    (engine, late[0], own(), SystemTime::now())
                };
                let before = look();
                std::thread::sleep(Duration::from_millis(milliseconds.parse().unwrap()));
                let after = look();
                let seconds = |a: i64, b: i64| (b - a) as f64 / frequency as f64;
                println!(
                    "{:.4} {:.4} {:.4} {:.4} {:.4} {:.4} {:.4}",
                    seconds(before.0[0], after.0[0]),
                    (after.0[1] - before.0[1]) as f64 / 1e3, (after.0[2] - before.0[2]) as f64 / 1e3, (after.0[3] - before.0[3]) as f64 / 1e3,
                    seconds(before.1, after.1), seconds(before.2, after.2), after.3.duration_since(before.3).unwrap().as_secs_f64(),
                );
            }
            // Several threads look at the clock all the time while its speed changes: it must not run back, nor jump.
            (Some("race"), Some(milliseconds)) => {
                let (stop, worst, longest, asked) = (AtomicBool::new(false), AtomicI64::new(0), AtomicI64::new(0), AtomicU64::new(0));
                std::thread::scope(|scope| {
                    for _ in 0..4 {
                        scope.spawn(|| {
                            let (mut last, mut last_real, mut times) = (unsafe { counter() }, SystemTime::now(), 0u64);
                            while !stop.load(Relaxed) {
                                let (now, real) = (unsafe { counter() }, SystemTime::now());
                                worst.fetch_min(now - last, Relaxed);
                                let real_ticks = real.duration_since(last_real).map_or(0, |d| (d.as_secs_f64() * frequency as f64) as i64);
                                // More than the highest speed in use could explain.
                                longest.fetch_max(now - last - 10 * real_ticks, Relaxed);
                                (last, last_real) = (now, real);
                                times += 1;
                            }
                            asked.fetch_add(times, Relaxed);
                        });
                    }
                    std::thread::sleep(Duration::from_millis(milliseconds.parse().unwrap()));
                    stop.store(true, Relaxed);
                });
                println!("{} {:.6} {}", worst.load(Relaxed), longest.load(Relaxed) as f64 / frequency as f64, asked.load(Relaxed));
            }
            _ => break,
        }
    }
}
