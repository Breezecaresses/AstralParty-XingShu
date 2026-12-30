//! 写进启动器日志、装进诊断包以前，先遮掉口令和能认出人的内容。
//! 同一个玩家前后用同一个代号，看日志的人对得上，但猜不出是谁。
use std::collections::{HashMap, HashSet};
use std::fs;
use std::io::Write;
use std::path::Path;
use std::sync::LazyLock;

use regex::Regex;
use sha2::{Digest, Sha256};

const GONE: &str = "[已遮]";
const USER: &str = "<用户>";
const COMPUTER: &str = "<电脑>";
const MAIL: &str = "<邮箱>";
const PHONE: &str = "<手机号>";
const ADDRESS: &str = "<IP>";
const NUMBER: &str = "<编号>";

// 记住的昵称和编号有上限，启动器开很久也不会越攒越多。
const MAX_KNOWN: usize = 4000;
// 一行太长时看得很慢，也没有人看，整行不带。
const MAX_LINE: usize = 64 * 1024;
const TOO_LONG: &str = "[这一行太长，没有带上]";

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
enum Kind { Player, Room, Watch, Replay }

impl Kind {
    fn name(self) -> &'static str {
        match self { Kind::Player => "玩家", Kind::Room => "房间", Kind::Watch => "观战码", Kind::Replay => "回放" }
    }

    fn named(name: &str) -> Option<Self> {
        [Kind::Player, Kind::Room, Kind::Watch, Kind::Replay].into_iter().find(|k| k.name() == name)
    }
}

/// 一行里等号或冒号前面那个词说的是什么。
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum Field { Secret, Header, Player, Players, Nick, Room, Watch, Replay }

enum Cover {
    Text(&'static str),
    Code(Kind, String),
    /// 日志里已经换好的代号，原样留着。
    Keep,
}

struct Span { start: usize, end: usize, cover: Cover }

/// 一行里要遮的几段，互不重叠。先找到的说了算。
#[derive(Default)]
struct Spans(Vec<Span>);

impl Spans {
    fn add(&mut self, line: &str, start: usize, end: usize, cover: Cover) {
        if start >= end { return; }
        // 整段都是口令时，里面零碎遮过的并成一处。
        if matches!(cover, Cover::Text(GONE)) { self.0.retain(|s| s.start < start || s.end > end || s.end - s.start == end - start); }
        let (mut from, mut free) = (start, Vec::new());
        for s in &self.0 {
            if s.end <= from || s.start >= end { continue; }
            if s.start > from { free.push((from, s.start)); }
            from = from.max(s.end);
        }
        if free.is_empty() && from == start {
            self.0.push(Span { start, end, cover });
        } else {
            // 一部分已经遮了，剩下的也不能露出来。
            if from < end { free.push((from, end)); }
            for (a, b) in free {
                if line[a..b].chars().any(char::is_alphanumeric) { self.0.push(Span { start: a, end: b, cover: Cover::Text(GONE) }); }
            }
        }
        self.0.sort_by_key(|s| s.start);
    }
}

fn rule(pattern: &str) -> Regex { Regex::new(pattern).expect("遮盖规则写错了") }

macro_rules! rules {
    ($($name:ident = $pattern:expr;)*) => { $(static $name: LazyLock<Regex> = LazyLock::new(|| rule($pattern));)* };
}

rules! {
    // 日志里已经换过的代号。
    CODED = r"(玩家|房间|观战码|回放)#([0-9a-f]{8})";
    COVERED = r"\[已遮\]|<用户>|<电脑>|<邮箱>|<手机号>|<IP>|<编号>";
    // 盘符后面的用户目录。正反斜杠、JSON 里的双反斜杠、\u5f20 这种写法都认。
    HOME = r#"(?i)[\\/](?:users|documents and settings)[\\/]+((?:\\u[0-9a-f]{4}|[^\\/:*?"<>|\r\n])+)"#;
    // 工作和学校账号的 OneDrive，文件夹名里写着单位。
    ONEDRIVE = r#"(?i)OneDrive - ([^\\/:*?"<>|\r\n]+)"#;
    BEARER = r"(?i)\b(?:bearer|basic)\s+([A-Za-z0-9+/=._~\-]{6,})";
    // 地址里问号后面的，和 用户名:口令@。
    URL_QUERY = r#"://[^\s?#"'<>]+[?#]([^\s"'<>\\]+)|[\w/]\?([\w.\-%\[\]]+=[^\s"'<>\\]+)"#;
    URL_USER = r#"://([^\s/?#@"'<>]+)@"#;
    KEY = r#"([\p{L}_][\p{L}\p{N}_.\-]*)(?:\\*["'])?\s*(?:=>|[:=：＝])\s*"#;
    NUMBER_LIST = r"^\s*-?\d+(?:\([^()]*\))?(?:\s*[,|/]\s*-?\d+(?:\([^()]*\))?)*";
    NEXT_FIELD = r"\s+[\w.]+\s*[=:]";
    // 句子里的写法。
    SAID_PLAYER = r"(?i)(?:玩家|队友|好友|账号|小号|主号|用户|player|\buid|dispatched for)(?:编号|id|无效)?[\s#:：(（=\-]*(\d{5,})";
    SAID_NICK = r"玩家\s*-?\d+\s*[(（](.*?)[)）]\s*(?:处于|bot|Bot|手牌|成功)";
    SAID_NICK_SHORT = r"玩家\s*-?\d+\s*[(（]([^()（）=]+)[)）]";
    LOGGED_IN = r"logged in as '(.*?)' \(";
    SAID_ROOM = r"(?i)(?:房间号?|房号|room)(?:编号|id)?[\s#:：(（=\-]*(\d{5,})";
    ROOM_PAIR = r"(?:收到|权威)=(\d{4,})";
    ROOM_HASH = r"#(\d{5,9})";
    SAID_WATCH = r"观战码[\s:：]*([A-Za-z0-9]{4,16})|观战[(（]([A-Za-z0-9]{4,16})[)）]";
    ID_CHANGE = r"\b(?:old|new)=(?:Some\()?(\d{4,})";
    SAID_REPLAY = r"(?i)(?:回放|replay)s?(?:编号|id)?[\s#:：=/\\]*(\d{6,})";
    SAID_SERIAL = r#"(?i)(?:--serial|\s-s)\s+"?([\w.:\-]{4,})|serialno\]\s*:\s*\[([^\]]+)\]"#;
    // adb 自己的说法：报错里的、无线连接的名字、设备列表。
    ADB_SERIAL = r"(?i)\bdevice '([^']{4,})'|\b(adb-[\w\-]+)\._adb-tls|^\s*([\w.:\-]{6,})(?:\t(?:device|unauthorized|offline|recovery)\b|\s+device (?:product|usb|model|transport_id):)";
    // 游戏自己的几种写法。正式版现在不打印聊天，打印了也不能带出去。
    CHAT = r"(?i)\bSendMsg\s*=+(.*)$";
    NEW_PLAYER = r"初始化玩家(.+)_(\d{4,})";
    GAME_PLAYER = r"当前角色Id(\d{4,})|\b(\d{5,})player\[";
    // 只听名字看不出来的凭证。
    JWT = r"\beyJ[A-Za-z0-9_\-]{6,}\.[A-Za-z0-9_\-]+(?:\.[A-Za-z0-9_\-]*)?";
    LONG_WORD = r"[A-Za-z0-9_\-]{28,}=*";
    LONG_BASE64 = r"[A-Za-z0-9+/]{60,}=*";
    SDK_FOLDER = r"(?i)BnSdk[\\/]+(?:\w+[\\/]+)?([0-9a-f]{16,})";
    EMAIL = r"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}";
    IPV4 = r"\d{1,3}(?:\.\d{1,3}){3,}";
    IPV6 = r"(?i)\b(?:[0-9a-f]{1,4}:){5,7}[0-9a-f]{1,4}\b|\b(?:fe80|f[cd][0-9a-f]{2}|2[0-9a-f]{3})(?::[0-9a-f]{1,4})*::(?:[0-9a-f]{1,4}(?::[0-9a-f]{1,4})*)?";
    IS_VERSION = r"(?i)(?:version|versions|版本|\bver|\bv|driver|build|sdk|assembly)[\w.]*['\x22]?\s*[:=：]?\s*['\x22]?v?$";
    PHONE_NUMBER = r"(?:\+?86[- ]?)?1[3-9]\d(?:\d{8}|[- ]\d{4}[- ]\d{4})";
    DIGITS = r"\d{4,}";
    WORD_WITH_DIGIT = r"[A-Za-z]+[0-9][A-Za-z0-9]*|[0-9]+[A-Za-z][A-Za-z0-9]*";
    HAS_PLAYER = r"(?i)player_?id|\buid\b|RuntimeIdentity";
    // 同样写 PID，有的是玩家编号，有的是进程编号。
    PROCESS = r"(?i)hello|hostname|process|tcp|gate|trust|conn=|进程";
}

/// 遮盖用的钥匙。留在日志文件夹里，不进诊断包，没有它代号对不回编号。
pub fn mark_key(dir: &Path) -> String {
    let path = dir.join("marks.key");
    let read = || fs::read_to_string(&path).ok().map(|t| t.trim().to_owned()).filter(|t| t.len() >= 32);
    if let Some(key) = read() { return key; }
    let key = format!("{}{}", uuid::Uuid::new_v4().simple(), uuid::Uuid::new_v4().simple());
    let made = fs::create_dir_all(dir).and_then(|_| fs::OpenOptions::new().write(true).create_new(true).open(&path))
        .and_then(|mut file| file.write_all(key.as_bytes()));
    // 另一个启动器进程可能刚写好，用它那一把。
    if made.is_ok() { key } else { read().unwrap_or(key) }
}

pub struct Redactor {
    key: String,
    /// 诊断包里用 玩家A，日志里先记成 玩家#1a2b3c4d：每次启动都要对得上。
    letters: bool,
    same: HashMap<String, String>,
    codes: HashMap<(Kind, String), usize>,
    used: HashMap<Kind, usize>,
    numbers: HashMap<String, Kind>,
    names: HashSet<String>,
    users: HashSet<String>,
    computer: Option<String>,
    spread_names: Option<Regex>,
    spread_users: Option<Regex>,
    stale: bool,
    hidden: usize,
}

impl Redactor {
    fn new(key: String, letters: bool) -> Self {
        Self {
            key, letters, same: HashMap::new(), codes: HashMap::new(), used: HashMap::new(), numbers: HashMap::new(),
            names: HashSet::new(), users: HashSet::new(), computer: None, spread_names: None, spread_users: None,
            stale: false, hidden: 0,
        }
    }

    pub fn for_log(key: String) -> Self { Self::new(key, false) }

    pub fn for_bundle(key: String) -> Self { Self::new(key, true) }

    /// 当前的 Windows 用户名和电脑名，单独出现时也遮。
    pub fn with_this_computer(mut self) -> Self {
        if let Ok(name) = std::env::var("USERNAME") { self.know_user(&name); }
        if let Some(name) = dirs::home_dir().and_then(|home| Some(home.file_name()?.to_string_lossy().into_owned())) { self.know_user(&name); }
        if let Ok(name) = std::env::var("COMPUTERNAME") { self.know_computer(&name); }
        self
    }

    pub fn know_user(&mut self, name: &str) {
        let name = name.trim();
        if stands_out(name, 3) && !COMMON_USERS.contains(&name.to_lowercase().as_str()) && self.users.len() < MAX_KNOWN {
            self.stale |= self.users.insert(name.to_owned());
        }
    }

    fn know_computer(&mut self, name: &str) {
        let name = name.trim();
        if stands_out(name, 4) && !COMMON_USERS.contains(&name.to_lowercase().as_str()) {
            self.computer = Some(name.to_owned());
            self.stale = true;
        }
    }

    /// 遮了几处。
    pub fn hidden(&self) -> usize { self.hidden }

    /// 先把所有文件看一遍，记下编号和昵称，别处单独出现时也认得出来。
    pub fn learn(&mut self, text: &str) {
        for line in text.lines().filter(|line| line.len() <= MAX_LINE) { self.scan(line, false); }
    }

    pub fn hide(&mut self, text: &str) -> String {
        let mut out = String::with_capacity(text.len());
        for whole in text.split_inclusive('\n') {
            let line = whole.trim_end_matches(['\r', '\n']);
            if line.len() > MAX_LINE {
                out.push_str(TOO_LONG);
                out.push_str(&whole[line.len()..]);
                continue;
            }
            let mut from = 0;
            for span in self.scan(line, true).0 {
                out.push_str(&line[from..span.start]);
                match span.cover {
                    Cover::Text(text) => out.push_str(text),
                    Cover::Code(kind, mark) => out.push_str(&self.code(kind, mark)),
                    Cover::Keep => out.push_str(&line[span.start..span.end]),
                }
                self.hidden += 1;
                from = span.end;
            }
            out.push_str(&line[from..]);
            out.push_str(&whole[line.len()..]);
        }
        out
    }

    fn mark(&self, what: &str, value: &str) -> String {
        hex::encode(&Sha256::digest(format!("{}|{what}|{value}", self.key))[..4])
    }

    fn code(&mut self, kind: Kind, mark: String) -> String {
        let mark = self.same.get(&mark).cloned().unwrap_or(mark);
        if !self.letters { return format!("{}#{mark}", kind.name()); }
        let used = self.used.entry(kind).or_default();
        let index = *self.codes.entry((kind, mark)).or_insert_with(|| { *used += 1; *used - 1 });
        format!("{}{}", kind.name(), letters(index))
    }

    fn scan(&mut self, line: &str, spread: bool) -> Spans {
        let mut spans = Spans::default();
        if !line.bytes().any(|b| b.is_ascii_alphanumeric()) && self.names.is_empty() && self.users.is_empty() { return spans; }
        // 这一行里说到的玩家。编号和昵称各只有一个时，就是同一个人。
        let (mut ids, mut nicks) = (HashSet::new(), HashSet::new());

        for m in CODED.captures_iter(line) {
            let (Some(kind), whole) = (Kind::named(&m[1]), m.get(0).unwrap()) else { continue };
            spans.add(line, whole.start(), whole.end(), if self.letters { Cover::Code(kind, m[2].to_owned()) } else { Cover::Keep });
        }
        for m in COVERED.find_iter(line) {
            if let Some(same) = [GONE, USER, COMPUTER, MAIL, PHONE, ADDRESS, NUMBER].into_iter().find(|t| *t == m.as_str()) {
                spans.add(line, m.start(), m.end(), Cover::Text(same));
            }
        }

        for m in HOME.captures_iter(line) {
            let name = m.get(1).unwrap();
            let full = line[name.end()..].starts_with(['\\', '/', '"']);
            let quoted = line[..m.get(0).unwrap().start()].trim_end_matches(|c: char| c == ':' || c.is_ascii_alphabetic()).ends_with('\'');
            // 后面不是分隔符时，名字到空格或标点为止。
            let cut = if full { name.as_str() } else if let (true, Some(end)) = (quoted, name.as_str().find('\'')) { &name.as_str()[..end] } else { name.as_str().split([' ', ',', ';', ')', '\'', ']', '}', '，', '。', '；', '）']).next().unwrap_or_default() };
            if cut.is_empty() || PUBLIC_FOLDERS.contains(&cut.to_lowercase().as_str()) { continue; }
            spans.add(line, name.start(), name.start() + cut.len(), Cover::Text(USER));
            let plain = serde_json::from_str::<String>(&format!("\"\\{cut}\"")).ok().filter(|_| cut.starts_with('u') && cut.contains("\\u"));
            // 网址里的 /users/ 不是用户目录，后面的词遮掉就行，不记。
            if !line[..name.start()].rsplit(char::is_whitespace).next().is_some_and(|word| word.contains("://")) { self.know_user(plain.as_deref().unwrap_or(cut)); }
        }

        for m in CHAT.captures_iter(line).chain(ONEDRIVE.captures_iter(line)) { cover(&mut spans, line, m.get(1), GONE); }
        for m in BEARER.captures_iter(line) { cover(&mut spans, line, m.get(1), GONE); }
        for m in URL_USER.captures_iter(line) { cover(&mut spans, line, m.get(1), GONE); }
        for m in URL_QUERY.captures_iter(line) { hide_query(&mut spans, line, m.get(1).or(m.get(2)).unwrap().range()); }

        let mut at = 0;
        while let Some(m) = KEY.captures_at(line, at) {
            at = m.get(0).unwrap().end();
            let Some(field) = field(&m[1], line) else { continue };
            let value = value_at(line, at, field);
            let text = &line[value.clone()];
            if is_blank(text) { continue; }
            match field {
                Field::Secret | Field::Header => spans.add(line, value.start, value.end, Cover::Text(GONE)),
                Field::Player => self.players(&mut spans, line, value, &mut ids),
                Field::Players => {
                    let end = NUMBER_LIST.find(&line[value.start..]).map_or(value.end, |m| value.end.max(value.start + m.end()));
                    self.players(&mut spans, line, value.start..end, &mut ids);
                }
                Field::Nick => self.nick(&mut spans, line, value, &mut nicks),
                Field::Room => self.digits(&mut spans, line, value, Kind::Room),
                Field::Watch => self.word(&mut spans, line, value, Kind::Watch),
                Field::Replay => self.word(&mut spans, line, value, Kind::Replay),
            }
        }

        for (rule, kind) in [(&SAID_PLAYER, Kind::Player), (&SAID_ROOM, Kind::Room), (&SAID_REPLAY, Kind::Replay), (&SAID_WATCH, Kind::Watch)] {
            for m in rule.captures_iter(line) {
                let value = m.get(1).or(m.get(2)).unwrap().range();
                match kind {
                    Kind::Player => self.players(&mut spans, line, value, &mut ids),
                    Kind::Room => self.digits(&mut spans, line, value, kind),
                    _ => self.word(&mut spans, line, value, kind),
                }
            }
        }
        if HAS_PLAYER.is_match(line) {
            for m in ID_CHANGE.captures_iter(line) { self.players(&mut spans, line, m.get(1).unwrap().range(), &mut ids); }
        }
        if line.contains("房间") {
            for m in ROOM_PAIR.captures_iter(line) { self.digits(&mut spans, line, m.get(1).unwrap().range(), Kind::Room); }
        }
        if line.contains("Room") {
            for m in ROOM_HASH.captures_iter(line) { self.digits(&mut spans, line, m.get(1).unwrap().range(), Kind::Room); }
        }
        let said = SAID_NICK.captures_iter(line).next().or_else(|| SAID_NICK_SHORT.captures(line)).or_else(|| LOGGED_IN.captures(line));
        if let Some(m) = said { self.nick(&mut spans, line, m.get(1).unwrap().range(), &mut nicks); }
        for m in SAID_SERIAL.captures_iter(line).chain(ADB_SERIAL.captures_iter(line)) { cover(&mut spans, line, m.iter().skip(1).flatten().next(), GONE); }
        for m in GAME_PLAYER.captures_iter(line) { self.players(&mut spans, line, m.get(1).or(m.get(2)).unwrap().range(), &mut ids); }
        if let Some(m) = NEW_PLAYER.captures(line) {
            self.nick(&mut spans, line, m.get(1).unwrap().range(), &mut nicks);
            self.players(&mut spans, line, m.get(2).unwrap().range(), &mut ids);
        }

        if let (1, 1, Some(id), Some(nick)) = (ids.len(), nicks.len(), ids.iter().next(), nicks.iter().next()) {
            if id != nick && self.same.len() < MAX_KNOWN && !self.same.contains_key(id) { self.same.entry(nick.clone()).or_insert_with(|| id.clone()); }
        }

        for m in JWT.find_iter(line) { spans.add(line, m.start(), m.end(), Cover::Text(GONE)); }
        for m in LONG_WORD.find_iter(line).chain(LONG_BASE64.find_iter(line)) {
            if looks_random(m.as_str()) { spans.add(line, m.start(), m.end(), Cover::Text(GONE)); }
        }
        for m in SDK_FOLDER.captures_iter(line) { cover(&mut spans, line, m.get(1), GONE); }
        // 网址里 @ 后面的是服务器，不是邮箱。
        for m in EMAIL.find_iter(line).filter(|m| !URL_USER.find_iter(line).any(|u| u.start() < m.end() && m.start() < u.end())) { spans.add(line, m.start(), m.end(), Cover::Text(MAIL)); }
        for m in IPV4.find_iter(line) {
            if is_address(line, m.start(), m.as_str()) { spans.add(line, m.start(), m.end(), Cover::Text(ADDRESS)); }
        }
        for m in IPV6.find_iter(line) { spans.add(line, m.start(), m.end(), Cover::Text(ADDRESS)); }

        if spread { self.spread(&mut spans, line); }
        for m in PHONE_NUMBER.find_iter(line) {
            if alone(line, m.start(), m.end()) { spans.add(line, m.start(), m.end(), Cover::Text(PHONE)); }
        }
        for m in DIGITS.find_iter(line) {
            if (15..=20).contains(&m.len()) && alone(line, m.start(), m.end()) { spans.add(line, m.start(), m.end(), Cover::Text(NUMBER)); }
        }
        spans
    }

    fn players(&mut self, spans: &mut Spans, line: &str, value: std::ops::Range<usize>, ids: &mut HashSet<String>) {
        for m in CODED.captures_iter(&line[value.clone()]) {
            if &m[1] == Kind::Player.name() { ids.insert(m[2].to_owned()); }
        }
        for m in DIGITS.find_iter(&line[value.clone()]) {
            if inside_mark(line, value.start + m.start()) { continue; }
            let mark = self.mark("玩家", m.as_str());
            ids.insert(mark.clone());
            self.know_number(m.as_str(), Kind::Player);
            spans.add(line, value.start + m.start(), value.start + m.end(), Cover::Code(Kind::Player, mark));
        }
    }

    fn digits(&mut self, spans: &mut Spans, line: &str, value: std::ops::Range<usize>, kind: Kind) {
        for m in DIGITS.find_iter(&line[value.clone()]) {
            if inside_mark(line, value.start + m.start()) { continue; }
            self.know_number(m.as_str(), kind);
            let mark = self.mark(kind.name(), m.as_str());
            spans.add(line, value.start + m.start(), value.start + m.end(), Cover::Code(kind, mark));
        }
    }

    /// 观战码和回放编号可以带字母。没有数字的词（例如 replay=False）不是。
    fn word(&mut self, spans: &mut Spans, line: &str, value: std::ops::Range<usize>, kind: Kind) {
        let text = &line[value.clone()];
        if CODED.is_match(text) || inside_mark(line, value.start) || text.chars().count() < 4 { return; }
        if kind == Kind::Replay && !text.bytes().any(|b| b.is_ascii_digit()) { return; }
        if text.bytes().all(|b| b.is_ascii_digit()) { self.know_number(text, kind); }
        else if stands_out(text, 5) && text.bytes().any(|b| b.is_ascii_digit()) && self.numbers.len() < MAX_KNOWN { self.numbers.insert(text.to_owned(), kind); }
        let mark = self.mark(kind.name(), text);
        spans.add(line, value.start, value.end, Cover::Code(kind, mark));
    }

    fn nick(&mut self, spans: &mut Spans, line: &str, value: std::ops::Range<usize>, nicks: &mut HashSet<String>) {
        let raw = &line[value.clone()];
        if let Some(m) = CODED.captures(raw) {
            if &m[1] == Kind::Player.name() { nicks.insert(m[2].to_owned()); }
            return;
        }
        if is_blank(raw) || COVERED.is_match(raw) { return; }
        // 引号里的转义写法和直接写的是同一个名字。
        let name = serde_json::from_str::<String>(&format!("\"{raw}\"")).unwrap_or_else(|_| raw.to_owned());
        let name = name.trim();
        if stands_out(name, 4) && !COMMON_WORDS.contains(&name.to_lowercase().as_str()) && self.names.len() < MAX_KNOWN {
            self.stale |= self.names.insert(name.to_owned());
        }
        let mark = self.mark("昵称", name);
        nicks.insert(mark.clone());
        spans.add(line, value.start, value.end, Cover::Code(Kind::Player, mark));
    }

    fn know_number(&mut self, number: &str, kind: Kind) {
        // 短的数字到处都是，只在写明是编号的地方遮。
        if number.len() >= 6 && self.numbers.len() < MAX_KNOWN { self.numbers.entry(number.to_owned()).or_insert(kind); }
    }

    /// 记下来的编号、昵称、用户名在别处单独出现。
    fn spread(&mut self, spans: &mut Spans, line: &str) {
        if self.stale {
            self.stale = false;
            self.spread_names = any_of(self.names.iter(), false);
            self.spread_users = any_of(self.users.iter().chain(&self.computer), true);
        }
        if let Some(rule) = &self.spread_users {
            for m in rule.find_iter(line).filter(|m| whole_word(line, m.start(), m.end())) {
                let computer = self.computer.as_ref().is_some_and(|name| name.eq_ignore_ascii_case(m.as_str()));
                spans.add(line, m.start(), m.end(), Cover::Text(if computer { COMPUTER } else { USER }));
            }
        }
        if let Some(rule) = &self.spread_names {
            for m in rule.find_iter(line).filter(|m| whole_word(line, m.start(), m.end())) {
                let name = serde_json::from_str::<String>(&format!("\"{}\"", m.as_str())).unwrap_or_else(|_| m.as_str().to_owned());
                spans.add(line, m.start(), m.end(), Cover::Code(Kind::Player, self.mark("昵称", &name)));
            }
        }
        if self.numbers.is_empty() { return; }
        for m in DIGITS.find_iter(line).filter(|m| !decimal(line, m.start(), m.end())).chain(WORD_WITH_DIGIT.find_iter(line)) {
            if let Some(&kind) = self.numbers.get(m.as_str()) { spans.add(line, m.start(), m.end(), Cover::Code(kind, self.mark(kind.name(), m.as_str()))); }
        }
    }
}

// 太常见的词，记成昵称或用户名会把日志遮得看不懂。写明是谁的地方照样遮。
const COMMON_WORDS: [&str; 34] = ["玩家", "房间", "队友", "己方", "手牌", "回放", "观战", "星枢", "启动器", "游戏", "模组", "插件", "日志",
    "home", "battle", "login", "name", "player", "true", "false", "null", "none", "room", "info", "warn", "error", "debug", "steam",
    "launcher", "xingshu", "runtime", "bilibili", "taptap", "unity"];
const COMMON_USERS: [&str; 26] = ["user", "users", "admin", "administrator", "public", "default", "all users", "guest", "owner", "test",
    "home", "root", "system", "steam", "game", "games", "windows", "desktop", "local", "temp", "data", "program", "player", "xingshu", "用户", "游戏"];
const PUBLIC_FOLDERS: [&str; 6] = ["public", "default", "all users", "default user", "%username%", "%userprofile%"];

/// 单独出现也不容易弄错的名字：中文两个字起，英文和数字看长度。
fn stands_out(name: &str, ascii: usize) -> bool {
    let long = name.chars().count();
    if !name.is_ascii() { return long >= 2; }
    long >= if name.bytes().all(|b| b.is_ascii_digit()) { 6 } else { ascii }
}

fn letters(mut index: usize) -> String {
    let mut out = Vec::new();
    loop {
        out.push(b'A' + (index % 26) as u8);
        if index < 26 { break; }
        index = index / 26 - 1;
    }
    out.iter().rev().map(|b| *b as char).collect()
}

fn cover(spans: &mut Spans, line: &str, found: Option<regex::Match>, text: &'static str) {
    if let Some(m) = found { spans.add(line, m.start(), m.end(), Cover::Text(text)); }
}

fn any_of<'a>(names: impl Iterator<Item = &'a String>, any_case: bool) -> Option<Regex> {
    let mut all: Vec<String> = Vec::new();
    for name in names {
        all.push(regex::escape(name));
        if name.is_ascii() { continue; }
        // JSON 和网址里的写法。
        let json: String = name.encode_utf16().map(|c| if c < 128 { regex::escape(&(c as u8 as char).to_string()) } else { format!(r"\\u{c:04x}") }).collect();
        let url: String = name.bytes().map(|b| if b.is_ascii_alphanumeric() { (b as char).to_string() } else { format!("%{b:02x}") }).collect();
        all.push(format!("(?i:{json})"));
        all.push(format!("(?i:{url})"));
    }
    if all.is_empty() { return None; }
    all.sort_by_key(|name| std::cmp::Reverse(name.len()));
    regex::RegexBuilder::new(&all.join("|")).case_insensitive(any_case).size_limit(64 << 20).build().ok()
}

fn before(line: &str, at: usize) -> Option<char> { line[..at].chars().next_back() }
fn after(line: &str, at: usize) -> Option<char> { line[at..].chars().next() }
fn alnum(c: Option<char>) -> bool { c.is_some_and(|c| c.is_ascii_alphanumeric()) }

/// 英文和数字的名字，前后不能再接着英文或数字。中文没有这个分界。
fn whole_word(line: &str, start: usize, end: usize) -> bool {
    !(alnum(after(line, start)) && alnum(before(line, start))) && !(alnum(before(line, end)) && alnum(after(line, end)))
}

/// 小数或版本号里的一段。
fn decimal(line: &str, start: usize, end: usize) -> bool {
    let digit = |c: Option<char>| c.is_some_and(|c| c.is_ascii_digit());
    line[..start].strip_suffix('.').is_some_and(|left| digit(left.chars().next_back()))
        || line[end..].strip_prefix('.').is_some_and(|right| digit(right.chars().next()))
}

/// 这串数字是单独的，不是更长的数字、小数或指纹的一段。
fn alone(line: &str, start: usize, end: usize) -> bool { whole_word(line, start, end) && !decimal(line, start, end) }

/// 代号后面那八位里也可能全是数字。
fn inside_mark(line: &str, at: usize) -> bool {
    CODED.find_iter(line).any(|m| m.start() <= at && at < m.end())
}

fn is_blank(value: &str) -> bool {
    matches!(value.trim().to_lowercase().as_str(), "" | "null" | "<null>" | "none" | "nil" | "true" | "false" | "undefined" | "unknown" | "未选择" | "0" | "-1" | "-" | "无" | "空" | "未知")
}

fn field(key: &str, line: &str) -> Option<Field> {
    let word = key.rsplit('.').next().unwrap_or(key);
    // 中文句子和英文键之间常常没有空格，只看紧挨着等号的那一半。
    let ascii = word.chars().next_back()?.is_ascii();
    let start = word.char_indices().rev().take_while(|(_, c)| c.is_ascii() == ascii).last()?.0;
    let name: String = word[start..].chars().filter(|c| !matches!(c, '_' | '-')).flat_map(char::to_lowercase).collect();
    let name = name.as_str();
    let ends = |all: &[&str]| all.iter().any(|end| name.ends_with(end));
    let has = |all: &[&str]| all.iter().any(|part| name.contains(part));

    if !ascii {
        return if ends(&["口令", "密码", "令牌", "凭证", "验证码", "校验码", "授权码", "序列号", "个性签名"]) || ["设备", "目标设备"].contains(&name) { Some(Field::Secret) }
            else if ends(&["昵称", "玩家名", "用户名", "名字"]) { Some(Field::Nick) }
            else if ends(&["玩家编号", "玩家", "账号", "小号", "主号", "申请人"]) { Some(Field::Player) }
            else if ends(&["房间号", "房间编号", "房间", "房号"]) { Some(Field::Room) }
            else if ends(&["观战码", "房间码", "邀请码"]) { Some(Field::Watch) }
            else if ends(&["回放编号", "回放"]) { Some(Field::Replay) }
            else { None };
    }
    if has(&["publickeytoken", "cancellationtoken"]) { return None; }
    if has(&["cookie", "authorization"]) { return Some(Field::Header); }
    if has(&["token", "secret", "password", "passwd", "credential", "apikey", "accesskey", "privatekey", "sessionkey", "authkey", "signature",
        "openid", "unionid", "authcode", "csrf", "deviceid", "machineid", "androidid", "hardwareid", "macaddress", "uniqueidentifier", "machineguid"])
        || ends(&["challenge", "ticket", "sessionid", "serial", "serialno", "serialnumber"])
        || ["pwd", "sign", "sig", "sid", "auth", "nonce", "otp", "jwt", "udid", "oaid", "imei", "hwid"].contains(&name) {
        return Some(Field::Secret);
    }
    if ends(&["spectatorcode", "watchcode", "invitecode", "joincode", "roomcode"]) || name == "code" && line.contains("WatchJoin") { return Some(Field::Watch); }
    if ends(&["replayid", "recordid", "matchid", "battleid"]) { return Some(Field::Replay); }
    if ends(&["displayname", "nickname", "playername", "username", "accountname", "friendname"]) || name == "nick"
        || name == "name" && HAS_PLAYER.is_match(line) { return Some(Field::Nick); }
    if ends(&["roomid", "roomids", "room", "roomno", "roomnumber"]) { return Some(Field::Room); }
    if ends(&["playerids", "players", "roster", "roomplayer", "uids", "userids", "friendids", "memberids"]) { return Some(Field::Players); }
    if ends(&["guid", "uuid"]) || ["gamepid", "sessionpid", "payloadpid", "actualpid"].contains(&name) { return None; }
    if name == "pid" { return (!PROCESS.is_match(line)).then_some(Field::Player); }
    if ends(&["playerid", "player", "uid", "userid", "accountid", "account", "roleid", "friendid", "memberid", "observerid", "steamid", "steamid64",
        "localpid", "expectedpid", "livepid", "followfriend", "follow", "sender", "recipient", "teammate"]) || name == "qq" { return Some(Field::Player); }
    None
}

/// 从等号后面起，这个值到哪里为止。
fn value_at(line: &str, from: usize, field: Field) -> std::ops::Range<usize> {
    let mut start = from;
    if line[start..].starts_with("Some(") { start += 5; }
    let rest = &line[start..];
    let slashes = rest.bytes().take_while(|b| *b == b'\\').count();
    if let Some(quote @ (b'"' | b'\'')) = rest.as_bytes().get(slashes).copied() {
        let inner = start + slashes + 1;
        return inner..closing_quote(line, inner, slashes, quote);
    }
    if field == Field::Header { return start..line.len(); }
    if let Some(open @ (b'[' | b'{' | b'(')) = rest.as_bytes().first().copied() {
        let close = match open { b'[' => ']', b'{' => '}', _ => ')' };
        // 花括号里另有自己的键，除了口令都逐个看。
        if open != b'{' || field == Field::Secret { return start..rest.find(close).map_or(line.len(), |i| start + i); }
    }
    let end = match field {
        // 名字里可以有空格，到下一个标点或下一个键为止。
        Field::Nick => {
            let stop = rest.find([',', ';', '|', ')', ']', '}', '"', '，', '；', '。', '）']).unwrap_or(rest.len());
            NEXT_FIELD.find(&rest[..stop]).map_or(stop, |m| m.start())
        }
        _ => rest.find(|c: char| c.is_whitespace() || matches!(c, ',' | ';' | '&' | '|' | ')' | ']' | '}' | '"' | '\'' | '\\' | '<' | '，' | '；' | '。' | '）')).unwrap_or(rest.len()),
    };
    start..start + end
}

fn closing_quote(line: &str, from: usize, slashes: usize, quote: u8) -> usize {
    let bytes = line.as_bytes();
    for at in from..bytes.len() {
        if bytes[at] != quote { continue; }
        let before = bytes[from..at].iter().rev().take_while(|b| **b == b'\\').count();
        if slashes == 0 && before % 2 == 1 || slashes > 0 && before != slashes { continue; }
        let end = at - slashes;
        // 昵称里可以有单引号，后面还接着字就不是结尾。
        if quote == b'\'' && after(line, at + 1).is_some_and(|c| !c.is_whitespace() && !matches!(c, ',' | ';' | ')' | ']' | '}' | '.' | '，' | '。' | '；')) { continue; }
        return end;
    }
    // 没有收尾的引号，宁可遮到行末。
    line.len()
}

/// 地址里的参数。看得懂又不涉及身份的留下，其余只留参数名。
fn hide_query(spans: &mut Spans, line: &str, query: std::ops::Range<usize>) {
    const KEPT: [&str; 9] = ["v", "ver", "version", "platform", "channel", "lang", "locale", "page", "limit"];
    let text = line[query.clone()].trim_end_matches([')', ',', '.', ';', ']', '}', '）', '，', '。']);
    let mut at = query.start;
    for pair in text.split('&') {
        let start = at;
        at += pair.len() + 1;
        let (name, value) = pair.split_once('=').unwrap_or(("", pair));
        let simple = value.len() <= 24 && value.bytes().all(|b| b.is_ascii_alphanumeric() || b"._-".contains(&b));
        if name.len() > 32 { spans.add(line, start, start + pair.len(), Cover::Text(GONE)); continue; }
        if value.is_empty() || simple && KEPT.contains(&name.to_lowercase().as_str()) { continue; }
        spans.add(line, start + pair.len() - value.len(), start + pair.len(), Cover::Text(GONE));
    }
}

/// 大小写和数字混在一起的长串。指纹只有小写，类名的大小写换得没有这么勤，都不算。
fn looks_random(text: &str) -> bool {
    // 路径和 场景名_指纹 这种拼起来的，要逐段看。
    text.split(['_', '-', '/']).any(|piece| {
        let has = |test: fn(&u8) -> bool| piece.bytes().filter(|b| test(b)).count() >= 2;
        let sort = |b: u8| (b.is_ascii_digit(), b.is_ascii_uppercase());
        let turns = piece.as_bytes().windows(2).filter(|w| sort(w[0]) != sort(w[1])).count();
        piece.len() >= 16 && turns * 20 >= piece.len() * 9
            && has(u8::is_ascii_digit) && has(u8::is_ascii_uppercase) && has(u8::is_ascii_lowercase)
    })
}

fn is_address(line: &str, start: usize, text: &str) -> bool {
    let parts: Vec<&str> = text.split('.').collect();
    let small: Vec<u32> = parts.iter().filter_map(|p| p.parse().ok()).filter(|n| *n < 256).collect();
    if parts.len() != 4 || small.len() != 4 || after(line, start + text.len()).is_some_and(|c| c.is_ascii_digit()) || matches!(small[0], 0 | 127) { return false; }
    let left = &line[..start];
    if IS_VERSION.is_match(left) || left.ends_with(|c: char| c.is_ascii_alphanumeric() || c == '.') { return false; }
    // 3.3.0.234 这种多半是版本号；网址和带端口的除外。
    let short = parts[..3].iter().all(|p| p.len() == 1);
    !short || left.ends_with("//") || line[start + text.len()..].starts_with(':') || small.iter().all(|n| *n == small[0])
}

#[cfg(test)]
mod tests {
    use super::*;

    fn bundle() -> Redactor { Redactor::for_bundle("k".repeat(32)) }
    fn hide(text: &str) -> String { bundle().hide(text) }

    #[test]
    fn every_way_to_write_a_secret_is_hidden() {
        for (line, kept) in [
            ("token=abc123def, state=ok", "token=[已遮], state=ok"),
            ("access_token: abc123def next", "access_token: [已遮] next"),
            (r#"{"accessToken":"abc \"x\" 1","n":1}"#, r#"{"accessToken":"[已遮]","n":1}"#),
            (r#"body="{\"session_token\":\"abc1\",\"n\":1}""#, r#"body="{\"session_token\":\"[已遮]\",\"n\":1}""#),
            ("token=one1 token=two2 token=three3", "token=[已遮] token=[已遮] token=[已遮]"),
            ("Authorization: Bearer abc.def-123", "Authorization: [已遮]"),
            ("sent Bearer abcdef123456 to it", "sent Bearer [已遮] to it"),
            ("Cookie: sid=1; other=2; third=3", "Cookie: [已遮]"),
            (r#"headers {"cookie": "a=1; b=2", "accept": "x"}"#, r#"headers {"cookie": "[已遮]", "accept": "x"}"#),
            ("登录口令：hunter2", "登录口令：[已遮]"),
            ("secret=Some(\"abc\")", "secret=Some(\"[已遮]\")"),
        ] {
            assert_eq!(hide(line), kept);
        }
        let url = hide("GET https://name:pw@example.com/a?code=zz9&version=3.3.0&key=yy8#frag=1 done");
        assert_eq!(url, "GET https://[已遮]@example.com/a?code=[已遮]&version=3.3.0&key=[已遮] done");
        assert_eq!(hide("(https://example.com/open?CuUBEigwMTEyNmRlNjA5YmY5)"), "(https://example.com/open?[已遮])");
        assert!(!hide("got eyJhbGciOi.eyJzdWIiOiIx.c2lnbmF0dXJl").contains("eyJ"));
        assert!(!hide("got Zk3fP0aQx8LmN2vB7tYw5sRd9HjC").contains("Zk3f"));
    }

    #[test]
    fn a_player_keeps_one_code_however_the_line_is_written() {
        let mut r = bundle();
        r.learn("RuntimeIdentity: gamePid=4321, playerId=7654321, Name='小测试', platformId=STEAM_CN");
        r.learn("玩家 7654322 (二号) 手牌清空(0张)");
        assert_eq!(
            r.hide("RuntimeIdentity: gamePid=4321, playerId=7654321, Name='小测试', platformId=STEAM_CN"),
            "RuntimeIdentity: gamePid=4321, playerId=玩家A, Name='玩家A', platformId=STEAM_CN");
        assert_eq!(r.hide("playerId=7654321 playerId=7654322 playerId=7654321"), "playerId=玩家A playerId=玩家B playerId=玩家A");
        assert_eq!(r.hide(r#"{"playerId":7654322,"displayName":"\u4e8c\u53f7"}"#), r#"{"playerId":玩家B,"displayName":"玩家B"}"#);
        assert_eq!(r.hide("RoomId-654321 RoomPlayer:7654321,7654322,98765"), "RoomId-房间A RoomPlayer:玩家A,玩家B,玩家C");
        assert_eq!(r.hide("小测试 离开了，编号 7654322"), "玩家A 离开了，编号 玩家B");
        assert_eq!(r.hidden(), 13);
    }

    #[test]
    fn the_launcher_log_lines_are_covered() {
        let mut r = bundle();
        let line = r.hide("RUNTIME_IDENTITY_UPDATE received on conn=c1: playerId=7654321, displayName=Some(\"It's \\\"me\\\"\"), platformId=Some(\"STEAM_CN\")");
        assert_eq!(line, "RUNTIME_IDENTITY_UPDATE received on conn=c1: playerId=玩家A, displayName=Some(\"玩家A\"), platformId=Some(\"STEAM_CN\")");
        let line = r.hide("updated: internalRoomId=Some(654321), spectatorCode=Some(\"AB12CD3\"), matchState=Playing, localPlayerId=Some(7654321)");
        assert_eq!(line, "updated: internalRoomId=Some(房间A), spectatorCode=Some(\"观战码A\"), matchState=Playing, localPlayerId=Some(玩家A)");
        assert_eq!(r.hide("Skipping entry skipped_player_id=7654322 room_id=654321"), "Skipping entry skipped_player_id=玩家B room_id=房间A");
        assert_eq!(r.hide("old=Some(7654321) -> new=7654322"), "old=Some(玩家A) -> new=玩家B");
        assert_eq!(r.hide("Queued replayId=1797000000000001 (mapType=3)"), "Queued replayId=回放A (mapType=3)");
        assert_eq!(r.hide("logged in as '某人' (Session: 1)"), "logged in as '玩家C' (Session: 1)");
        assert_eq!(r.hide("结算截图: XingShu_Settlement_20261230_Room654321.png"), "结算截图: XingShu_Settlement_20261230_Room房间A.png");
    }

    #[test]
    fn user_folders_are_hidden_in_every_spelling() {
        for (line, kept) in [
            (r"at C:\Users\张三\AppData\Local\x.log", r"at C:\Users\<用户>\AppData\Local\x.log"),
            (r"at c:\users\Zhang San\AppData", r"at c:\users\<用户>\AppData"),
            ("C:/Users/张三/AppData/LocalLow", "C:/Users/<用户>/AppData/LocalLow"),
            (r#"{"path":"C:\\Users\\张三\\AppData"}"#, r#"{"path":"C:\\Users\\<用户>\\AppData"}"#),
            (r#"{"path":"C:\\Users\\\u5f20\u4e09\\AppData"}"#, r#"{"path":"C:\\Users\\\<用户>\\AppData"}"#),
            (r"\\?\C:\Users\张三 不存在", r"\\?\C:\Users\<用户> 不存在"),
            (r"C:\Users\Public\Documents", r"C:\Users\Public\Documents"),
        ] {
            assert_eq!(hide(line), kept);
        }
        let mut r = bundle();
        r.know_user("Zhangsan1");
        r.know_user("ab");
        r.know_computer("DESKTOP-QWE123");
        assert_eq!(r.hide("owner zhangsan1 on DESKTOP-QWE123; ab zhangsan12"), "owner <用户> on <电脑>; ab zhangsan12");
        // 从路径里认出来的名字，别处单独出现也遮。
        r.learn(r"C:\Users\王小明\x");
        assert_eq!(r.hide("由 王小明 打开"), "由 <用户> 打开");
    }

    #[test]
    fn addresses_mail_and_phones_are_hidden() {
        assert_eq!(hide("from 203.0.113.7:7878 to 127.0.0.1:25890"), "from <IP>:7878 to 127.0.0.1:25890");
        assert_eq!(hide("https://8.8.8.8/x and fe80::1c2d:3e4f"), "https://<IP>/x and <IP>");
        assert_eq!(hide("mail a.b+c@example.com, call 13800001111"), "mail <邮箱>, call <手机号>");
        assert_eq!(hide("steam 76561190000000001"), "steam <编号>");
    }

    #[test]
    fn versions_times_and_fingerprints_stay_readable() {
        for line in [
            "[2026-12-30 14:12:33.123] XingShu.Runtime, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null",
            "游戏 3.3.0.234 / 资源 234，启动器 0.3.10，驱动 Driver: 32.0.15.7652",
            "sha256 9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08",
            "HOOKS_MVID:0f8fad5b-d9cb-469f-a165-70867728950e",
            "[Canvas.Instance] Index=3, Name='UICanvas', RenderMode=ScreenSpaceOverlay",
            "[EventSystem.Dump] Reason=ActiveSceneChanged_3e4cf0123456789abcdef0123456789a; ScanScope=Active",
            "E:/Game/AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/Defaults2/Assets34/scene.bundle",
            "[SceneLoaded] Name=Home, BuildIndex=-1, Mode=Single",
            "ready; enabled=True; replay=False; cards=5; room=0; epoch=1797000000",
            "HostName='[XingShu] Utility Runtime', PID=23456",
            "TCP security gate PASSED for PID=123456: image=AstralParty_CN.exe",
            "at BnSdk.Utils.LuckyBaiYinMobileConfigOptions.CompiledExpressionsDuplicateName (System.String x)",
            "starengine_BuildPC_CN_TAPTAP_20261214/CN_TAPTAP_V3.2.1",
            "[HandDock] nativeModalHidden=True; window=FightWindow",
            "真的要退出吗? 是",
        ] {
            assert_eq!(hide(line), line);
        }
    }

    #[test]
    fn codes_in_the_log_match_the_ones_in_the_bundle() {
        let key = "k".repeat(32);
        let mut log = Redactor::for_log(key.clone());
        let line = log.hide("playerId=7654321, displayName=Some(\"小测试\") room_id=654321");
        assert!(!line.contains("7654321") && !line.contains("小测试") && !line.contains("654321"));
        // 换一次启动，还是同一个代号。
        assert_eq!(Redactor::for_log(key.clone()).hide("playerId=7654321").split_once('=').unwrap().1, &line[9..line.find(',').unwrap()]);
        // 已经遮过的再遮一次也不变。
        assert_eq!(log.hide(&line), line);

        let mut r = Redactor::for_bundle(key);
        r.learn(&line);
        assert_eq!(r.hide("Name='小测试', playerId=7654321"), "Name='玩家A', playerId=玩家A");
        assert_eq!(r.hide(&line), "playerId=玩家A, displayName=Some(\"玩家A\") room_id=房间A");
        assert_ne!(Redactor::for_log("z".repeat(32)).hide("playerId=7654321"), Redactor::for_log("k".repeat(32)).hide("playerId=7654321"));
    }

    #[test]
    fn a_phone_cannot_be_told_from_its_serial() {
        for (line, kept) in [
            ("设备: R5CR30ABCDE", "设备: [已遮]"),
            ("目标设备: 1234567890ABCDEF", "目标设备: [已遮]"),
            ("设备: 未选择", "设备: 未选择"),
            ("设备: adb-R5CR30ABCDE-abcDEF._adb-tls-connect._tcp", "设备: [已遮]"),
            ("connected to adb-R5CR30ABCDE-abcDEF._adb-tls-connect._tcp", "connected to [已遮]._adb-tls-connect._tcp"),
            ("adb.exe: device 'R5CR30ABCDE' not found", "adb.exe: device '[已遮]' not found"),
            ("R5CR30ABCDE\tdevice", "[已遮]\tdevice"),
            ("R5CR30ABCDE     device product:dm1q model:SM_S9110", "[已遮]     device product:dm1q model:SM_S9110"),
            ("[ro.serialno]: [R5CR30ABCDE]", "[ro.serialno]: [[已遮]]"),
            ("Direct3D device lost", "Direct3D device lost"),
            ("图形设备: NVIDIA", "图形设备: NVIDIA"),
        ] { assert_eq!(hide(line), kept); }
    }

    #[test]
    fn what_the_game_itself_may_print_is_hidden() {
        for (line, kept) in [
            ("SendMsg=========晚上来打吗，我家在那边", "SendMsg=========[已遮]"),
            ("#BattleData#玩家：初始化玩家Test_Nick_7654321", "#BattleData#玩家：初始化玩家玩家A_玩家A"),
            ("未找到换位申请数据：申请人=7654321，被申请人=7654322。", "未找到换位申请数据：申请人=玩家A，被申请人=玩家B。"),
            ("当前角色Id7654321, 找不到玩家数据", "当前角色Id玩家A, 找不到玩家数据"),
            ("7654321player[0]", "玩家Aplayer[0]"),
            ("sender=7654321 recipient=7654322 state=ok", "sender=玩家A recipient=玩家B state=ok"),
        ] { assert_eq!(hide(line), kept); }
    }

    #[test]
    fn the_school_in_a_onedrive_path_is_hidden() {
        assert_eq!(hide(r"C:\Users\Li Si\OneDrive - 幸福大学\图片\XingShu\a.png"), r"C:\Users\<用户>\OneDrive - [已遮]\图片\XingShu\a.png");
        assert_eq!(hide(r"D:\OneDrive\图片\a.png"), r"D:\OneDrive\图片\a.png");
    }

    #[test]
    fn a_line_too_long_to_read_is_left_out() {
        let long = "7654321,".repeat(MAX_LINE / 8 + 1);
        assert_eq!(hide(&format!("前\r\n{long}\r\n后\n")), format!("前\r\n{TOO_LONG}\r\n后\n"));
    }

    #[test]
    fn letters_go_on_after_z() {
        assert_eq!([0, 25, 26, 27, 701, 702].map(letters), ["A", "Z", "AA", "AB", "ZZ", "AAA"]);
    }

    #[test]
    fn the_key_is_made_once_and_shared() {
        let dir = tempfile::tempdir().unwrap();
        let key = mark_key(&dir.path().join("logs"));
        assert_eq!(key.len(), 64);
        assert_eq!(mark_key(&dir.path().join("logs")), key);
    }
}
