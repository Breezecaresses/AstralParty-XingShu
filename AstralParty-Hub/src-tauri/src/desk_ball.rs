//! The ball on the desktop. While a game is in front, the ball is in there and the plugin draws it. Otherwise it is out
//! here, in a small window of its own.
//!
//! One thread looks at Windows and at the connected games, asks the rules what follows from that, and does it. Commands
//! and the bridge only leave it a note. So nobody waits for the windows, and no lock is held while one of them answers.

mod prefs;
mod rules;
mod window;

use std::{
    collections::HashMap,
    path::{Path, PathBuf},
    sync::{
        Arc, Mutex, MutexGuard,
        atomic::{AtomicBool, Ordering},
        mpsc::{self, Receiver, RecvTimeoutError, Sender},
    },
    time::{Duration, Instant},
};

use serde::Serialize;
use tauri::{AppHandle, Emitter, Manager, WebviewWindow};
use tokio::sync::oneshot;
use tracing::warn;

use prefs::Leave;
use rules::{BallState, DeskBall, Kind, Latch, Out, Phase, Rules, Seen};
use window::{Handle, Window};

use crate::{
    extension_center::{self, ExtensionCenter},
    game_front,
    xing_shu::bridge::{protocol::BridgeEnvelope, server::BridgeServer},
};

pub(crate) const LABEL: &str = "desk-ball";
pub(crate) const PANEL: &str = "desk-ball-panel";
/// Told in HELLO_ACK. Without it the plugin keeps its ball in the game.
pub(crate) const CAPABILITY: &str = "desk_ball";
pub(crate) const STATE: &str = "BALL_STATE";
const COMMAND: &str = "BALL_COMMAND";

const SAVE_MS: u64 = 500;
const LIST_MS: u64 = 2_000;
/// Unity writes its preferences when the game closes.
const READ_MS: u64 = 2_000;
const PANEL_TICK: u64 = 50;
/// So often the mouse is looked at while it is let through at the edge of the ball.
const EDGE_TICK: u64 = 15;
/// The page tells of the edge at most every 100 ms. The mouse may have crossed the ball since, and stay on the other side.
const EDGE_MS: u64 = 150;
/// Windows may take a moment to give the focus to the small window.
const FOCUS_MS: u64 = 400;
const OPEN_AGAIN_MS: u64 = 2_000;
const OPEN_TRIES: u32 = 5;
/// A new page has to be heard from before it hears anything, and nobody can tell when it listens.
const ECHO_MS: [u64; 3] = [0, 150, 600];

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
enum Side {
    Ball,
    Panel,
    Hub,
}

impl Side {
    fn of(label: &str) -> Self {
        match label {
            LABEL => Self::Ball,
            PANEL => Self::Panel,
            _ => Self::Hub,
        }
    }
}

/// Which commands a window may use.
pub(crate) fn allows(label: &str, command: &str) -> bool {
    match command {
        "desk_ball_state" | "desk_ball_settings" | "desk_ball_open_hub" => matches!(label, "main" | LABEL | PANEL),
        "desk_ball_report" => label == "main",
        "desk_ball_edge" => label == LABEL,
        "desk_ball_grab" | "desk_ball_flip" | "desk_ball_look" | "desk_ball_figure" | "desk_ball_back" | "desk_ball_hide"
            | "desk_ball_ask" | "desk_ball_panel" => matches!(label, LABEL | PANEL),
        _ => label == "main",
    }
}

#[derive(Debug)]
enum Note {
    /// A window is ready to be used, or could not be made.
    Opened { side: Side, window: Option<Window> },
    Link { id: String, pid: u32 },
    Heard { id: String, pid: u32, state: Box<BallState> },
    Lose { id: String },
    /// A page has asked for the state for the first time, so it can draw.
    Ready(Side),
    Grab,
    /// The mouse is in the window of the ball, but beside the ball.
    Edge,
    Flip { id: String, on: bool },
    Look(String),
    Figure(i64),
    Settings { shown: Option<bool>, leave: Option<Leave>, size: Option<f64> },
    Panel { by: Side, kind: Option<Kind>, width: f64, height: f64, done: oneshot::Sender<()> },
    Back,
    Report { installation: String, launching: bool, failed: bool, plugin: bool },
}

struct Shared {
    notes: Sender<Note>,
    /// Taken by the thread when it starts.
    first: Mutex<Option<(Receiver<Note>, Rules)>>,
    view: Mutex<DeskBall>,
    file: PathBuf,
    unsaved: Mutex<Option<Vec<u8>>>,
    over: AtomicBool,
}

fn lock<T>(value: &Mutex<T>) -> MutexGuard<'_, T> {
    value.lock().unwrap_or_else(|broken| broken.into_inner())
}

#[derive(Clone)]
pub struct Desk(Arc<Shared>);

impl Desk {
    pub fn new(dir: &Path) -> Self {
        let file = prefs::file(dir);
        let rules = Rules::new(prefs::load(&file));
        let (notes, received) = mpsc::channel();
        let view = Mutex::new(rules.view(""));
        Self(Arc::new(Shared {
            notes, first: Mutex::new(Some((received, rules))), view, file, unsaved: Mutex::new(None), over: AtomicBool::new(false),
        }))
    }

    fn note(&self, note: Note) {
        let _ = self.0.notes.send(note);
    }

    fn over(&self) -> bool {
        self.0.over.load(Ordering::SeqCst)
    }

    fn write(&self) {
        let Some(bytes) = lock(&self.0.unsaved).take() else { return };
        if let Err(error) = prefs::store(&self.0.file, &bytes) {
            warn!(code = %error.code, "The ball on the desktop could not be saved: {}", error.message);
        }
    }

    // -- From the bridge ---------------------------------------------------------------------------------------------

    pub fn connected(&self, id: &str, pid: u32) {
        self.note(Note::Link { id: id.into(), pid });
    }

    /// Only for a connection whose process was verified.
    pub fn accept(&self, id: &str, pid: u32, payload: serde_json::Value) {
        match serde_json::from_value::<BallState>(payload) {
            Ok(state) => self.note(Note::Heard { id: id.into(), pid, state: Box::new(state) }),
            Err(error) => warn!("Invalid ball state on {id}: {error}"),
        }
    }

    pub fn lost(&self, id: &str) {
        self.note(Note::Lose { id: id.into() });
    }

    #[cfg(test)]
    pub(crate) fn noted(&self) -> Vec<String> {
        lock(&self.0.first).as_ref().map(|(notes, _)| notes.try_iter().map(|note| format!("{note:?}")).collect()).unwrap_or_default()
    }
}

/// Starts it, once the main window is there. Does nothing when it runs already or is not meant to.
pub fn begin(app: &AppHandle) {
    let Some(desk) = app.try_state::<Desk>().map(|desk| desk.inner().clone()) else { return };
    let Some(bridge) = app.try_state::<Arc<BridgeServer>>().map(|bridge| bridge.inner().clone()) else { return };
    let Some((notes, rules)) = lock(&desk.0.first).take() else { return };
    let keeper = Keeper::new(app.clone(), desk, bridge, rules);
    if let Err(error) = std::thread::Builder::new().name("desk-ball".into()).spawn(move || keeper.run(notes)) {
        warn!("The ball on the desktop did not start: {error}");
    }
}

/// Whether the player wants it on the desktop.
pub fn is_shown(app: &AppHandle) -> bool {
    app.try_state::<Desk>().is_some_and(|desk| lock(&desk.0.view).shown)
}

pub fn show(app: &AppHandle, shown: bool) {
    let _ = leave(app, Note::Settings { shown: Some(shown), leave: None, size: None });
}

/// The launcher closes. Without the two windows nothing keeps it open.
pub fn shut(app: &AppHandle) {
    if let Some(desk) = app.try_state::<Desk>() {
        desk.0.over.store(true, Ordering::SeqCst);
        desk.write();
    }
    for label in [LABEL, PANEL] {
        if let Some(window) = app.get_webview_window(label) {
            let _ = window.destroy();
        }
    }
}

/// A window that is made when it is needed.
#[derive(Default)]
struct Slot {
    window: Option<Window>,
    opening: bool,
    /// Its page can draw. It may say so before the window is known in here.
    ready: bool,
}

impl Slot {
    fn handle(&self) -> Option<Handle> {
        self.window.as_ref().map(|window| window.handle)
    }

    /// The window, once there is something to see in it.
    fn usable(&self) -> Option<Handle> {
        self.handle().filter(|_| self.ready)
    }

    fn drop_window(&mut self) {
        if let Some(window) = self.window.take() {
            let _ = window.page.destroy();
            self.ready = false;
        }
    }

    /// Making a page takes a while, and the ball must not stand still meanwhile.
    fn open(&mut self, side: Side, app: &AppHandle, desk: &Desk) {
        if self.opening || self.window.is_some() {
            return;
        }
        (self.opening, self.ready) = (true, false);
        let (app, desk) = (app.clone(), desk.clone());
        std::thread::spawn(move || {
            let (label, title) = if side == Side::Ball { (LABEL, "星枢悬浮球") } else { (PANEL, "星枢悬浮球小窗") };
            let window = window::open(&app, label, title, side == Side::Panel)
                .inspect_err(|error| warn!("{label} could not be opened: {error}"))
                .ok();
            // The launcher may have closed in the meantime.
            if desk.over() && let Some(window) = &window {
                let _ = window.page.destroy();
            }
            desk.note(Note::Opened { side, window });
        });
    }
}

#[derive(Default)]
struct Panel {
    slot: Slot,
    kind: Option<Kind>,
    told: Option<Kind>,
    size: (f64, f64),
    /// It has just opened and is to take the focus.
    fresh: bool,
    /// What was in front when it opened. Until the focus arrives this is no reason to close. It is still owed the focus
    /// while the ball has it, which happens when that is clicked.
    before: Option<Handle>,
    arrived: bool,
    since: u64,
    echo: Vec<u64>,
    done: Vec<oneshot::Sender<()>>,
}

impl Panel {
    fn close(&mut self) {
        self.kind = None;
        self.fresh = false;
    }

    /// The player closed it. Whatever was in front before comes back, and not just any window.
    fn dismiss(&mut self, ball: Option<Handle>) {
        let now = window::foreground().map(|(now, _)| now);
        if let Some(before) = self.before.take().filter(|before| before.exists())
            && now.is_some() && (now == self.slot.handle() || now == ball)
        {
            window::focus(before);
        }
        self.close();
    }
}

#[derive(Serialize, Clone)]
struct Shown {
    kind: Option<Kind>,
}

struct Keeper {
    app: AppHandle,
    desk: Desk,
    bridge: Arc<BridgeServer>,
    began: Instant,
    rules: Rules,
    view: DeskBall,
    ball: Slot,
    open_at: u64,
    tries: u32,
    /// The mouse goes through the window of the ball, until it is somewhere else.
    edge: bool,
    /// The page has spoken of the edge, and that is good until then.
    edge_until: u64,
    panel: Panel,
    latch: Latch,
    installation: String,
    /// The program of the chosen game, and its process as soon as it was seen.
    game: Option<PathBuf>,
    game_pid: Option<u32>,
    list_at: u64,
    /// The last process in front that was compared with it.
    compared: Option<(u32, bool)>,
    windows: HashMap<u32, Handle>,
    read_at: Option<u64>,
    save_at: Option<u64>,
    /// Something changed after the last step. The next one comes at once.
    again: bool,
}

impl Keeper {
    fn new(app: AppHandle, desk: Desk, bridge: Arc<BridgeServer>, rules: Rules) -> Self {
        Self {
            app, desk, bridge, rules,
            began: Instant::now(),
            view: DeskBall::default(),
            ball: Slot::default(),
            open_at: 0,
            tries: 0,
            edge: false,
            edge_until: 0,
            panel: Panel::default(),
            latch: Latch::default(),
            installation: String::new(),
            game: None,
            game_pid: None,
            list_at: 0,
            compared: None,
            windows: HashMap::new(),
            read_at: None,
            save_at: None,
            again: false,
        }
    }

    fn now(&self) -> u64 {
        self.began.elapsed().as_millis() as u64
    }

    fn run(mut self, notes: Receiver<Note>) {
        while !self.desk.over() {
            let wait = Duration::from_millis(self.wait());
            let first = if self.rules.moving() {
                // Waiting for a note is as coarse as the clock of Windows, which would make a jump stutter.
                std::thread::sleep(wait);
                None
            } else {
                match notes.recv_timeout(wait) {
                    Ok(note) => Some(note),
                    Err(RecvTimeoutError::Timeout) => None,
                    Err(RecvTimeoutError::Disconnected) => return,
                }
            };
            for note in first.into_iter().chain(notes.try_iter()) {
                self.take(note);
            }
            self.step();
        }
        self.desk.write();
    }

    fn wait(&mut self) -> u64 {
        if std::mem::take(&mut self.again) {
            return 0;
        }
        let now = self.now();
        let mut wait = self.rules.wait(now);
        if self.panel.kind.is_some() {
            wait = wait.min(PANEL_TICK);
        }
        if self.edge || now < self.edge_until {
            wait = wait.min(EDGE_TICK);
        }
        for at in self.save_at.iter().chain(&self.read_at).chain(&self.panel.echo) {
            wait = wait.min(at.saturating_sub(now));
        }
        wait
    }

    fn take(&mut self, note: Note) {
        let now = self.now();
        match note {
            Note::Link { id, pid } => self.rules.link(&id, pid, now),
            Note::Heard { id, pid, state } => self.rules.heard(&id, pid, *state, now),
            Note::Lose { id } => {
                self.rules.lose(&id, now);
                if self.rules.games().next().is_none() {
                    self.list_at = now;
                    self.read_at = Some(now + READ_MS);
                }
            }
            Note::Opened { side, window } => {
                let slot = if side == Side::Ball { &mut self.ball } else { &mut self.panel.slot };
                slot.opening = false;
                slot.window = window;
                if side == Side::Panel && self.panel.slot.window.is_none() {
                    self.panel.close();
                }
            }
            Note::Ready(Side::Ball) => self.ball.ready = true,
            Note::Ready(Side::Panel) => {
                self.panel.slot.ready = true;
                self.panel.echo = ECHO_MS.map(|ms| now + ms).into();
            }
            Note::Ready(Side::Hub) => {}
            Note::Grab => {
                self.latch.grabbed(self.panel.kind.is_some_and(Kind::takes_focus), now);
                if let Some(cursor) = window::cursor() {
                    self.rules.grab(cursor);
                }
            }
            Note::Edge => self.edge_until = now + EDGE_MS,
            Note::Flip { id, on } => self.rules.flip(&id, on, now),
            Note::Look(look) => self.rules.look(&look, now),
            Note::Figure(id) => self.rules.figure(id, now),
            Note::Settings { shown, leave, size } => {
                self.rules.settings(shown, leave);
                if let Some(size) = size {
                    self.rules.resize(size);
                }
                if shown.is_some() {
                    (self.tries, self.open_at) = (0, 0);
                }
            }
            Note::Panel { by, kind, width, height, done } => {
                self.panel.done.push(done);
                self.ask_panel(by, kind, (width, height), now);
            }
            Note::Back => self.back(),
            Note::Report { installation, launching, failed, plugin } => {
                self.rules.report(launching, failed, plugin, now);
                if installation != self.installation {
                    self.choose(installation, now);
                }
            }
        }
    }

    fn step(&mut self) {
        let now = self.now();
        self.keep_ball(now);
        let seen = self.look(now);
        let out = self.rules.step(&seen);
        self.tend_edge(&seen);
        // A click that leads into the game leaves the focus to that.
        if out.tap && self.latch.tapped(now) && !self.view.turn {
            self.panel.dismiss(self.ball.handle());
        }
        // The page stops painting when it hears that the ball is not out here any more, and starts when it hears that
        // it is. Both are better seen from behind.
        if let (None, Some(ball)) = (&out.place, self.ball.handle()) {
            window::hide(ball);
        }
        self.tend_panel(&out, &seen, now);
        self.publish();
        if let (Some(place), Some(ball)) = (out.place, self.ball.handle()) {
            window::show(ball, place);
        }
        for (id, command) in out.say {
            self.bridge.send_envelope_to(&id, &BridgeEnvelope::new(COMMAND, command));
        }
        if let Some(motion) = out.motion {
            let _ = self.app.emit_to(LABEL, "desk-ball://drag", motion);
        }
        if out.tap {
            let _ = self.app.emit_to(LABEL, "desk-ball://tap", ());
        }
        for done in self.panel.done.drain(..) {
            let _ = done.send(());
        }
        if !self.rules.moving() {
            self.read_preferences(now);
        }
        self.save(out.save, now);
    }

    // -- What is seen ------------------------------------------------------------------------------------------------

    fn look(&mut self, now: u64) -> Seen {
        let screens = window::screens();
        let in_front = window::foreground();
        let front = in_front.map(|(_, pid)| pid);
        let front_is_game = front.is_some_and(|pid| self.is_game(pid));
        if front_is_game {
            self.game_pid = front;
        }
        let games: Vec<(String, u32)> = self.rules.games().map(|(id, pid)| (id.to_owned(), pid)).collect();
        let running = if games.is_empty() { self.game_runs(now) } else { None };
        self.windows.retain(|pid, window| window.exists() && games.iter().any(|(_, one)| one == pid));
        let mut clients = Vec::new();
        let mut matches = Vec::new();
        for (id, pid) in games {
            if !self.windows.contains_key(&pid) && !self.rules.moving()
                && let Some(window) = window::window_of(pid)
            {
                self.windows.insert(pid, window);
            }
            if let Some(area) = self.windows.get(&pid).and_then(|window| window::client(*window, pid)) {
                clients.push((pid, area));
            }
            if let Some(session) = self.bridge.get_runtime_session(&id) {
                matches.push((id, session.in_match));
            }
        }
        Seen {
            now,
            front,
            front_is_game,
            full: in_front.and_then(|(window, pid)| window::full(window, pid, &screens)),
            running,
            lost_alive: self.rules.lost_pid().map(window::alive),
            clients,
            matches,
            screens,
            cursor: window::cursor().unwrap_or_default(),
            held: self.rules.dragged() && window::held(),
            still: window::still(),
        }
    }

    fn is_game(&mut self, pid: u32) -> bool {
        let Some(program) = self.game.as_deref().filter(|_| pid != std::process::id()) else { return false };
        if let Some((_, is)) = self.compared.filter(|(known, _)| *known == pid) {
            return is;
        }
        match window::is_program(pid, program) {
            Some(is) => {
                self.compared = Some((pid, is));
                is
            }
            None => self.game_pid == Some(pid),
        }
    }

    /// Whether the chosen game runs without being connected. The list of processes is only read while nothing else tells.
    fn game_runs(&mut self, now: u64) -> Option<bool> {
        let Some(program) = self.game.as_deref() else { return Some(false) };
        if self.game_pid.is_some_and(window::alive) {
            return Some(true);
        }
        if self.game_pid.take().is_none() && now < self.list_at || self.rules.moving() {
            return None;
        }
        self.list_at = now + LIST_MS;
        self.game_pid = window::running(program);
        Some(self.game_pid.is_some())
    }

    fn choose(&mut self, installation: String, now: u64) {
        self.game = self.app.try_state::<ExtensionCenter>()
            .and_then(|center| extension_center::get_game(&center.db, &installation).ok())
            .and_then(|game| game.executable_path)
            .map(PathBuf::from);
        self.installation = installation;
        self.rules.other_game();
        self.game_pid = None;
        self.compared = None;
        self.list_at = now;
        self.read_at = Some(now);
    }

    fn read_preferences(&mut self, now: u64) {
        if self.read_at.is_none_or(|at| now < at) {
            return;
        }
        self.read_at = None;
        match self.rules.phase() {
            Phase::Idle => {
                if let Some(found) = self.game.as_deref().and_then(prefs::read) {
                    self.rules.found(found);
                    self.again = true;
                }
            }
            // It writes them when it closes.
            Phase::Starting | Phase::Unlinked => self.read_at = Some(now + READ_MS),
            // The game tells by itself, and after that it is read again.
            Phase::Inside | Phase::Away => {}
        }
    }

    // -- What is done ------------------------------------------------------------------------------------------------

    fn keep_ball(&mut self, now: u64) {
        let wanted = self.rules.saved.shown;
        if self.ball.handle().is_some_and(|ball| !wanted || !ball.exists()) {
            self.ball.drop_window();
            self.panel.close();
            self.panel.slot.drop_window();
        }
        if wanted && self.ball.handle().is_none() && !self.ball.opening && self.tries < OPEN_TRIES && now >= self.open_at {
            self.tries += 1;
            self.open_at = now + OPEN_AGAIN_MS;
            self.ball.open(Side::Ball, &self.app, &self.desk);
        }
        self.rules.set_page(self.ball.usable().is_some());
    }

    /// Around the ball there is room for what it does. Whatever lies behind that can be clicked as if it were not there.
    fn tend_edge(&mut self, seen: &Seen) {
        self.edge = (self.edge || seen.now < self.edge_until) && self.rules.on_edge(seen.cursor, &seen.screens);
        if let Some(ball) = self.ball.handle() {
            window::let_through(ball, self.edge);
        }
    }

    fn ask_panel(&mut self, by: Side, kind: Option<Kind>, size: (f64, f64), now: u64) {
        let open = self.panel.kind;
        let Some(kind) = kind else {
            if by == Side::Ball && self.view.turn {
                // It was clicked to get back into the game.
                self.panel.close();
            } else {
                self.panel.dismiss(self.ball.handle());
            }
            return;
        };
        let busy = open.is_some_and(Kind::takes_focus);
        // Its page measures what it shows and asks again. By then it may be closed.
        if !self.rules.resting() || by == Side::Panel && open.is_none() || kind == Kind::Tip && busy {
            return;
        }
        if kind == Kind::Menu && !busy && !self.latch.opens(now) {
            return;
        }
        self.panel.size = size;
        if open != Some(kind) {
            self.panel.kind = Some(kind);
            self.panel.fresh = kind.takes_focus() && !busy;
        }
    }

    fn tend_panel(&mut self, out: &Out, seen: &Seen, now: u64) {
        if out.lifted {
            self.panel.dismiss(self.ball.handle());
        } else if !self.rules.resting() {
            self.panel.close();
        }
        if self.panel.slot.handle().is_some_and(|window| !window.exists()) {
            self.panel.close();
            self.panel.slot.drop_window();
        }
        if let Some(kind) = self.panel.kind {
            self.panel.slot.open(Side::Panel, &self.app, &self.desk);
            if let (Some(own), Some((middle, side, screen))) = (self.panel.slot.usable(), self.rules.box_of(&seen.screens)) {
                let (width, height) = self.panel.size;
                window::show(own, rules::beside(kind, width, height, middle, side, screen));
                self.follow_focus(kind, own, now);
            }
        }
        if self.panel.kind.is_none() {
            if window::foreground().is_some_and(|(front, _)| Some(front) != self.ball.handle()) {
                self.panel.before = None;
            }
            if self.rules.phase() == Phase::Inside {
                // There is no use for it in the game, and a page needs its memory.
                self.panel.slot.drop_window();
            } else if let Some(window) = self.panel.slot.handle() {
                window::hide(window);
            }
        }
        let shown = Shown { kind: self.panel.kind };
        if self.panel.kind != self.panel.told {
            self.panel.told = self.panel.kind;
            let _ = self.app.emit("desk-ball://panel", shown.clone());
        }
        if self.panel.echo.iter().any(|at| now >= *at) {
            self.panel.echo.retain(|at| now < *at);
            let _ = self.app.emit_to(PANEL, "desk-ball://panel", shown);
        }
    }

    /// The menu and the picker take the focus, and close when the player goes elsewhere.
    fn follow_focus(&mut self, kind: Kind, own: Handle, now: u64) {
        if !kind.takes_focus() {
            return;
        }
        if std::mem::take(&mut self.panel.fresh) {
            let ball = self.ball.handle();
            self.panel.before = window::foreground().map(|(front, _)| front)
                .filter(|front| Some(*front) != ball && *front != own)
                .or(self.panel.before);
            (self.panel.arrived, self.panel.since) = (false, now);
            window::focus(own);
            return;
        }
        match window::foreground() {
            Some((front, _)) if front == own => self.panel.arrived = true,
            Some((front, _)) if self.panel.arrived || Some(front) != self.panel.before && now >= self.panel.since + FOCUS_MS => {
                self.latch.closed(now);
                self.panel.close();
            }
            _ => {}
        }
    }

    fn publish(&mut self) {
        let mut view = self.rules.view(&self.installation);
        view.panel = self.panel.kind;
        if view == self.view {
            return;
        }
        *lock(&self.desk.0.view) = view.clone();
        if view.shown != self.view.shown {
            crate::tray_ball(&self.app, view.shown);
        }
        // Once for all. A page hears what is sent to another window as well.
        let _ = self.app.emit("desk-ball://state", &view);
        self.view = view;
    }

    fn back(&self) {
        let pid = self.rules.back_to().or(self.game_pid).or_else(|| self.game.as_deref().and_then(window::running));
        // It waits for the two windows to change places, and the ball should not.
        if let Some(pid) = pid {
            std::thread::spawn(move || game_front::bring(pid));
        }
    }

    fn save(&mut self, changed: bool, now: u64) {
        if changed {
            match prefs::bytes(&self.rules.for_disk()) {
                Ok(bytes) => {
                    *lock(&self.desk.0.unsaved) = Some(bytes);
                    self.save_at.get_or_insert(now + SAVE_MS);
                }
                Err(error) => warn!(code = %error.code, "The ball on the desktop could not be saved: {}", error.message),
            }
        }
        if self.save_at.is_some_and(|at| now >= at) && !self.rules.moving() {
            self.save_at = None;
            self.desk.write();
        }
    }
}

// -- Commands --------------------------------------------------------------------------------------------------------

fn desk(app: &AppHandle) -> Result<Desk, String> {
    app.try_state::<Desk>().map(|desk| desk.inner().clone()).ok_or_else(|| "悬浮球没有开启。".into())
}

fn leave(app: &AppHandle, note: Note) -> Result<(), String> {
    desk(app)?.note(note);
    Ok(())
}

#[tauri::command]
pub(crate) fn desk_ball_state(window: WebviewWindow) -> Result<DeskBall, String> {
    let desk = desk(window.app_handle())?;
    desk.note(Note::Ready(Side::of(window.label())));
    let view = lock(&desk.0.view).clone();
    Ok(view)
}

#[tauri::command]
pub(crate) fn desk_ball_grab(app: AppHandle) -> Result<(), String> {
    leave(&app, Note::Grab)
}

/// Comes again and again while the mouse moves there.
#[tauri::command]
pub(crate) fn desk_ball_edge(app: AppHandle) -> Result<(), String> {
    leave(&app, Note::Edge)
}

#[tauri::command]
pub(crate) fn desk_ball_flip(app: AppHandle, id: String, on: bool) -> Result<(), String> {
    leave(&app, Note::Flip { id, on })
}

#[tauri::command]
pub(crate) fn desk_ball_look(app: AppHandle, look: String) -> Result<(), String> {
    leave(&app, Note::Look(look))
}

/// 0 is the character that is played most.
#[tauri::command]
pub(crate) fn desk_ball_figure(app: AppHandle, id: i64) -> Result<(), String> {
    leave(&app, Note::Figure(id))
}

#[tauri::command]
pub(crate) fn desk_ball_back(app: AppHandle) -> Result<(), String> {
    leave(&app, Note::Back)
}

#[tauri::command]
pub(crate) fn desk_ball_open_hub(app: AppHandle) {
    crate::show_main_window(&app);
}

#[tauri::command]
pub(crate) fn desk_ball_hide(app: AppHandle) -> Result<(), String> {
    leave(&app, Note::Settings { shown: Some(false), leave: None, size: None })
}

#[derive(Serialize, Clone)]
struct Ask {
    what: String,
    name: Option<String>,
}

/// Starting a game and changing a preset go the way of the buttons in the main window, with all its checks.
#[tauri::command]
pub(crate) fn desk_ball_ask(app: AppHandle, what: String, name: Option<String>) -> Result<(), String> {
    if !matches!(what.as_str(), "launch" | "preset") || name.as_ref().is_some_and(|name| name.chars().count() > 200) {
        return Err("悬浮球不支持此操作。".into());
    }
    app.emit_to("main", "desk-ball://ask", Ask { what, name }).map_err(|error| error.to_string())
}

/// Answers once the small window is where it belongs.
#[tauri::command]
pub(crate) async fn desk_ball_panel(window: WebviewWindow, kind: Option<Kind>, width: f64, height: f64) -> Result<(), String> {
    let (done, placed) = oneshot::channel();
    leave(window.app_handle(), Note::Panel { by: Side::of(window.label()), kind, width, height, done })?;
    let _ = placed.await;
    Ok(())
}

#[tauri::command]
pub(crate) fn desk_ball_settings(app: AppHandle, shown: Option<bool>, leave: Option<Leave>, size: Option<f64>) -> Result<(), String> {
    self::leave(&app, Note::Settings { shown, leave, size })
}

/// `problem` says in words why a game did not start. Empty while there is none. `plugin`: one is installed.
#[tauri::command]
pub(crate) fn desk_ball_report(
    app: AppHandle, installation_id: Option<String>, launching: bool, problem: Option<String>, plugin: Option<bool>,
) -> Result<(), String> {
    leave(&app, Note::Report {
        installation: installation_id.unwrap_or_default(),
        launching,
        failed: problem.is_some_and(|problem| !problem.trim().is_empty()),
        plugin: plugin.unwrap_or(true),
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn each_window_has_its_own_commands() {
        for command in ["desk_ball_grab", "desk_ball_flip", "desk_ball_look", "desk_ball_figure", "desk_ball_back", "desk_ball_hide", "desk_ball_ask", "desk_ball_panel"] {
            assert!(allows(LABEL, command) && allows(PANEL, command) && !allows("main", command), "{command}");
        }
        for command in ["desk_ball_state", "desk_ball_settings", "desk_ball_open_hub"] {
            assert!(allows(LABEL, command) && allows(PANEL, command) && allows("main", command), "{command}");
        }
        assert!(allows("main", "desk_ball_report") && !allows(LABEL, "desk_ball_report"));
        assert!(allows(LABEL, "desk_ball_edge") && !allows(PANEL, "desk_ball_edge") && !allows("main", "desk_ball_edge"));
        for label in ["splash", "preview", ""] {
            assert!(!allows(label, "desk_ball_state") && !allows(label, "launcher_start"));
        }
        assert!(allows("main", "launcher_start") && !allows(LABEL, "launcher_start") && !allows(PANEL, "quit_hub_app"));
    }

    #[test]
    fn a_state_that_makes_no_sense_is_left_out() {
        let temp = tempfile::tempdir().unwrap();
        let desk = Desk::new(temp.path());
        desk.connected("conn", 7);
        desk.accept("conn", 7, serde_json::json!({ "ready": "yes" }));
        desk.accept("conn", 7, serde_json::json!({ "ready": true, "look": "ufo", "quick": null, "cells": null, "later": 1 }));
        desk.lost("conn");
        let notes = desk.noted();
        assert_eq!(notes.len(), 3, "{notes:?}");
        assert!(notes[1].contains("ufo"), "{notes:?}");
    }

    #[test]
    fn the_last_change_is_written_when_the_launcher_closes() {
        let temp = tempfile::tempdir().unwrap();
        let desk = Desk::new(temp.path());
        desk.write();
        assert!(!prefs::file(temp.path()).exists());
        *lock(&desk.0.unsaved) = Some(b"{\"shown\":false}".to_vec());
        desk.write();
        assert!(!lock(&Desk::new(temp.path()).0.view).shown);
    }
}
