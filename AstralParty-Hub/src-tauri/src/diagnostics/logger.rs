use std::fmt;
use std::fs;
use std::io::{self, Write};
use std::path::{Path, PathBuf};
use std::sync::{Mutex, OnceLock, TryLockError};
use std::time::Duration;

use chrono::{Local, NaiveDate};
use tracing::level_filters::LevelFilter;
use tracing_subscriber::fmt::{format::Writer, time::FormatTime};
use tracing_subscriber::{layer::SubscriberExt, util::SubscriberInitExt, EnvFilter, Layer};

use crate::diagnostics::redact::{mark_key, Redactor};

const KEEP_DAYS: i64 = 3;
const MAX_FILE_BYTES: u64 = 5 * 1024 * 1024;
const FULL: &str = "今天的日志已到上限，后面的不再记。\n";

static FILE_LOG: OnceLock<FileLog> = OnceLock::new();

pub struct HubLogger;

impl HubLogger {
    /// 启动器日志放在哪：和数据库在同一个文件夹里，清理缓存碰不到。
    pub fn folder() -> Option<PathBuf> {
        dirs::data_dir().map(|dir| dir.join("com.xingshu.hub").join("logs"))
    }

    pub fn init() {
        let filter = EnvFilter::try_from_default_env()
            .unwrap_or_else(|_| EnvFilter::new("info,astralparty_hub=debug"));

        let fmt_layer = tracing_subscriber::fmt::layer()
            .with_target(false)
            .compact();

        // 正式版没有控制台，另写一份到文件。写不了就只剩控制台，启动器照常运行。
        let file = Self::folder().map(|dir| FILE_LOG.get_or_init(|| FileLog::new(dir)));
        let file_layer = file.map(|log| {
            tracing_subscriber::fmt::layer()
                .with_ansi(false)
                .with_timer(LocalClock)
                .compact()
                .with_writer(move || FileWriter(log))
                .with_filter(LevelFilter::INFO)
        });

        let _ = tracing_subscriber::registry()
            .with(filter)
            .with(fmt_layer)
            .with(file_layer)
            .try_init();

        if let Some(log) = file {
            log.write(&format!("{} 星枢启动器 {} 启动，进程 {}\n", now(), env!("CARGO_PKG_VERSION"), std::process::id()));
            record_panics(log);
        }
    }
}

fn now() -> String { Local::now().format("%Y-%m-%d %H:%M:%S%.3f").to_string() }

struct LocalClock;

impl FormatTime for LocalClock {
    fn format_time(&self, w: &mut Writer<'_>) -> fmt::Result { w.write_str(&now()) }
}

// 正式版崩溃时进程当场结束，所以在这里写完再交给原来的处理。
fn record_panics(log: &'static FileLog) {
    let before = std::panic::take_hook();
    std::panic::set_hook(Box::new(move |info| {
        let said = info.payload().downcast_ref::<&str>().map(|s| (*s).to_owned())
            .or_else(|| info.payload().downcast_ref::<String>().cloned()).unwrap_or_default();
        let place = info.location().map(ToString::to_string).unwrap_or_default();
        let thread = std::thread::current().name().unwrap_or("未命名").to_owned();
        log.write_crash(&format!("{} 崩溃：{said}（位置 {place}，线程 {thread}）\n", now()));
        before(info);
    }));
}

/// 每条日志一次写完，不经过缓冲：崩溃前的最后几行最有用。
struct FileWriter(&'static FileLog);

impl Write for FileWriter {
    fn write(&mut self, buf: &[u8]) -> io::Result<usize> {
        self.0.write(&String::from_utf8_lossy(buf));
        Ok(buf.len())
    }
    fn flush(&mut self) -> io::Result<()> { Ok(()) }
}

struct FileLog {
    dir: PathBuf,
    key: String,
    today: fn() -> NaiveDate,
    limit: u64,
    state: Mutex<LogState>,
}

struct LogState {
    redactor: Redactor,
    day: Option<NaiveDate>,
    file: Option<fs::File>,
    full: bool,
}

impl FileLog {
    fn new(dir: PathBuf) -> Self {
        Self::with(dir, || Local::now().date_naive(), MAX_FILE_BYTES)
    }

    fn with(dir: PathBuf, today: fn() -> NaiveDate, limit: u64) -> Self {
        let key = mark_key(&dir);
        let redactor = Redactor::for_log(key.clone()).with_this_computer();
        Self { dir, key, today, limit, state: Mutex::new(LogState { redactor, day: None, file: None, full: false }) }
    }

    fn write(&self, text: &str) {
        let mut state = self.state.lock().unwrap_or_else(|e| e.into_inner());
        self.append(&mut state, text, false);
    }

    /// 崩溃的可能正是在写日志的线程，等不到锁就另开一次文件。
    fn write_crash(&self, text: &str) {
        for _ in 0..20 {
            match self.state.try_lock() {
                Ok(mut state) => return self.append(&mut state, text, true),
                Err(TryLockError::Poisoned(e)) => return self.append(&mut e.into_inner(), text, true),
                Err(TryLockError::WouldBlock) => std::thread::sleep(Duration::from_millis(10)),
            }
        }
        let text = Redactor::for_log(self.key.clone()).with_this_computer().hide(text);
        if let Ok(mut file) = open(&self.dir, (self.today)()) { let _ = file.write_all(text.as_bytes()); }
    }

    fn append(&self, state: &mut LogState, text: &str, crash: bool) {
        let today = (self.today)();
        if state.day != Some(today) {
            state.day = Some(today);
            state.full = false;
            state.file = None;
            remove_old(&self.dir, today);
        }
        // 这一刻被别的程序占着就下一条再试，不能一整天都不记。
        if state.file.is_none() { state.file = open(&self.dir, today).ok(); }
        let Some(file) = state.file.as_mut() else { return };
        if state.full && !crash { return; }
        let text = state.redactor.hide(text);
        // 别的启动器进程也在写同一个文件，每次都看实际大小。
        let size = file.metadata().map_or(0, |m| m.len());
        if !crash && size + text.len() as u64 > self.limit {
            state.full = true;
            if size < self.limit { let _ = file.write_all(FULL.as_bytes()); }
            return;
        }
        let _ = file.write_all(text.as_bytes());
    }
}

fn file_name(day: NaiveDate) -> String { format!("launcher-{}.log", day.format("%Y%m%d")) }

fn day_of(name: &str) -> Option<NaiveDate> {
    let day = NaiveDate::parse_from_str(name.strip_prefix("launcher-")?.strip_suffix(".log")?, "%Y%m%d").ok()?;
    (file_name(day) == name).then_some(day)
}

// 只往末尾添：几个启动器进程写同一个文件，也不会盖掉彼此的。
fn open(dir: &Path, day: NaiveDate) -> io::Result<fs::File> {
    fs::create_dir_all(dir)?;
    fs::OpenOptions::new().create(true).append(true).open(dir.join(file_name(day)))
}

/// 文件夹里的启动器日志，新的在前。
pub(crate) fn log_files(dir: &Path) -> Vec<PathBuf> {
    let mut found: Vec<_> = fs::read_dir(dir).into_iter().flatten().flatten()
        .filter_map(|entry| Some((day_of(entry.file_name().to_str()?)?, entry.path()))).collect();
    found.sort_by(|a, b| b.0.cmp(&a.0));
    found.into_iter().map(|(_, path)| path).take(KEEP_DAYS as usize).collect()
}

fn remove_old(dir: &Path, today: NaiveDate) {
    for entry in fs::read_dir(dir).into_iter().flatten().flatten() {
        let Some(day) = entry.file_name().to_str().and_then(day_of) else { continue };
        if (today - day).num_days() >= KEEP_DAYS { let _ = fs::remove_file(entry.path()); }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::sync::Arc;

    fn day() -> NaiveDate { NaiveDate::from_ymd_opt(2026, 3, 1).unwrap() }
    fn log(dir: &Path, limit: u64) -> FileLog { FileLog::with(dir.join("logs"), day, limit) }
    fn read(dir: &Path) -> String { fs::read_to_string(dir.join("logs/launcher-20260301.log")).unwrap() }

    #[test]
    fn only_the_last_three_days_are_kept() {
        let dir = tempfile::tempdir().unwrap();
        let logs = dir.path().join("logs");
        fs::create_dir_all(&logs).unwrap();
        for name in ["launcher-20260226.log", "launcher-20260227.log", "launcher-20260228.log", "launcher-20250301.log", "notes-20200101.log", "launcher-x.log"] {
            fs::write(logs.join(name), "旧").unwrap();
        }
        log(dir.path(), MAX_FILE_BYTES).write("新\n");
        let mut left: Vec<_> = fs::read_dir(&logs).unwrap().map(|e| e.unwrap().file_name().into_string().unwrap()).collect();
        left.sort();
        assert_eq!(left, ["launcher-20260227.log", "launcher-20260228.log", "launcher-20260301.log", "launcher-x.log", "marks.key", "notes-20200101.log"]);
        let names: Vec<_> = log_files(&logs).iter().map(|p| p.file_name().unwrap().to_str().unwrap().to_owned()).collect();
        assert_eq!(names, ["launcher-20260301.log", "launcher-20260228.log", "launcher-20260227.log"]);
    }

    #[test]
    fn a_full_file_stops_but_still_takes_a_crash() {
        let dir = tempfile::tempdir().unwrap();
        let log = log(dir.path(), 60);
        for _ in 0..20 { log.write("一二三四五\n"); }
        let text = read(dir.path());
        assert_eq!(text.matches("一二三四五").count(), 3);
        assert_eq!(text.matches("已到上限").count(), 1);
        log.write_crash("崩溃：示例\n");
        assert!(read(dir.path()).ends_with("崩溃：示例\n"));
    }

    #[test]
    fn two_processes_do_not_cut_each_other_off() {
        let dir = tempfile::tempdir().unwrap();
        let both = [Arc::new(log(dir.path(), MAX_FILE_BYTES)), Arc::new(log(dir.path(), MAX_FILE_BYTES))];
        std::thread::scope(|scope| {
            for (i, log) in both.iter().enumerate() {
                scope.spawn(move || for n in 0..200 { log.write(&format!("第{i}个 第{n}行 完\n")); });
            }
        });
        let text = read(dir.path());
        assert_eq!(text.lines().count(), 400);
        assert!(text.lines().all(|line| line.starts_with('第') && line.ends_with('完')));
    }

    #[test]
    fn nothing_personal_reaches_the_file_and_a_held_lock_does_not_lose_the_crash() {
        let dir = tempfile::tempdir().unwrap();
        let log = log(dir.path(), MAX_FILE_BYTES);
        log.write("playerId=7654321, displayName=Some(\"小测试\")\n");
        let held = log.state.lock().unwrap();
        log.write_crash("崩溃：打不开 C:\\Users\\张三\\x.db，token=abc123\n");
        drop(held);
        let text = read(dir.path());
        assert!(!text.contains("7654321") && !text.contains("小测试") && !text.contains("张三") && !text.contains("abc123"), "{text}");
        assert!(text.contains("崩溃：打不开"));
    }

    #[test]
    fn a_file_that_could_not_be_opened_is_tried_again() {
        let dir = tempfile::tempdir().unwrap();
        let logs = dir.path().join("logs");
        let log = FileLog::with(logs.clone(), day, MAX_FILE_BYTES);
        let blocker = logs.join("launcher-20260301.log");
        fs::create_dir(&blocker).unwrap();
        log.write("第一条\n");
        fs::remove_dir(&blocker).unwrap();
        log.write("第二条\n");
        assert_eq!(read(dir.path()), "第二条\n");
    }

    #[test]
    fn a_folder_that_cannot_be_made_is_not_fatal() {
        let dir = tempfile::tempdir().unwrap();
        fs::write(dir.path().join("logs"), "占着名字的文件").unwrap();
        log(dir.path(), MAX_FILE_BYTES).write("照常运行\n");
        assert_eq!(fs::read_to_string(dir.path().join("logs")).unwrap(), "占着名字的文件");
    }
}
