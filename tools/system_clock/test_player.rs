//! Stands in for `UnityPlayer.dll` and `GameAssembly.dll` in the tests: a library that imports the clocks and, like
//! the engine, `version.dll`.
#![allow(non_snake_case)]

#[link(name = "kernel32")]
unsafe extern "system" {
    fn QueryPerformanceCounter(ticks: *mut i64) -> i32;
    fn GetTickCount() -> u32;
    fn GetTickCount64() -> u64;
}
#[link(name = "winmm")]
unsafe extern "system" {
    fn timeGetTime() -> u32;
}
#[link(name = "version")]
unsafe extern "system" {
    fn GetFileVersionInfoSizeW(file: *const u16, zero: *mut u32) -> u32;
    fn GetFileVersionInfoW(file: *const u16, zero: u32, size: u32, out: *mut u8) -> i32;
    fn VerQueryValueW(block: *const u8, what: *const u16, out: *mut *const u32, size: *mut u32) -> i32;
}

/// Ticks of the counter, then milliseconds three times.
#[unsafe(no_mangle)]
pub extern "system" fn clocks(out: &mut [i64; 4]) {
    unsafe {
        QueryPerformanceCounter(&mut out[0]);
        out[1] = GetTickCount() as i64;
        out[2] = GetTickCount64() as i64;
        out[3] = timeGetTime() as i64;
    }
}

#[unsafe(no_mangle)]
pub extern "system" fn counter() -> i64 {
    let mut ticks = 0;
    unsafe { QueryPerformanceCounter(&mut ticks) };
    ticks
}

/// The two upper numbers of the version of a file, through all three calls that everybody uses.
#[unsafe(no_mangle)]
pub extern "system" fn version_of(file: *const u16) -> u32 {
    unsafe {
        let mut zero = 0;
        let size = GetFileVersionInfoSizeW(file, &mut zero);
        let mut block = vec![0u8; size as usize];
        let (mut fixed, mut length) = (std::ptr::null(), 0);
        let root = [b'\\' as u16, 0];
        if size == 0 || GetFileVersionInfoW(file, 0, size, block.as_mut_ptr()) == 0 || VerQueryValueW(block.as_ptr(), root.as_ptr(), &mut fixed, &mut length) == 0 {
            return 0;
        }
        fixed.add(2).read_unaligned()
    }
}
