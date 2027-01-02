//! Who holds the ball: the desktop or a game. Nothing in here touches the system. It is told what was seen and when, and
//! answers where the window of the ball belongs, what each game is told and whether there is something to save.
//!
//! The one rule above all others: there is always one ball and never two. Where that cannot be had, two for a moment are
//! better than none.

use std::collections::BTreeMap;

use serde::{Deserialize, Serialize};

use super::prefs::{self, Found, Leave, Quick, Saved};

/// The ball is 21 cells wide, with room around it for smoke, jumps and whatever looks out of it.
pub const CELLS: i32 = 21;
pub const ROOM: i32 = 4;
const SPAN: i32 = CELLS + 2 * ROOM;
/// Nobody makes the cells of a ball larger than this, whatever a game says.
const MOST_PART: f64 = 40.0;

// How long a game has to be out of sight, or back in front, before it counts.
const AWAY_MS: u64 = 300;
const BACK_MS: u64 = 120;
/// The page paints before the ball in the game goes, so that it does not blink.
const PAINT_MS: u64 = 150;
/// A game that does not answer shows its ball all the same.
const ANSWER_MS: u64 = 400;
/// It answers before its next picture is out.
const DRAWN_MS: u64 = 50;
/// Whoever still shows a ball so long after being told to put it away has taken it back.
const KEEPS_MS: u64 = 1_000;
/// Only a ball that was just left behind jumps out of the game. Later on the window may be anywhere.
const JUST_LEFT_MS: u64 = 1_000;
const LOST_MS: u64 = 10_000;
const START_MS: u64 = 180_000;
/// A plugin that knows of the desktop speaks up as soon as it is connected. An old one never does.
const SILENT_MS: u64 = 8_000;
/// The launcher is done, and no game has come up.
const NO_GAME_MS: u64 = 30_000;
/// Steam closes a game and starts it again.
const GONE_MS: u64 = 5_000;
const CONFIRM_MS: u64 = 5_000;
const MOTION_MS: u64 = 33;
/// The mouse may slip this far in a click, in logical pixels.
const SLIP: f64 = 6.0;
const FROM_RIGHT: f64 = 44.0;
/// A taskbar that hides comes up when the mouse touches the edge of the screen, so this much of it stays free.
const FREE: f64 = 2.0;

const MOVING_TICK: u64 = 8;
const TICK: u64 = 200;
const IDLE_TICK: u64 = 1_000;

#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct Point {
    pub x: f64,
    pub y: f64,
}

/// On the whole desktop, in real pixels.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct Area {
    pub left: i32,
    pub top: i32,
    pub right: i32,
    pub bottom: i32,
}

impl Area {
    fn width(self) -> f64 {
        f64::from(self.right) - f64::from(self.left)
    }

    fn height(self) -> f64 {
        f64::from(self.bottom) - f64::from(self.top)
    }

    fn distance(self, p: Point) -> f64 {
        let x = (f64::from(self.left) - p.x).max(p.x - f64::from(self.right)).max(0.0);
        let y = (f64::from(self.top) - p.y).max(p.y - f64::from(self.bottom)).max(0.0);
        x.hypot(y)
    }

    /// The nearest point that keeps `room` from every side. In the middle where there is no such point.
    fn inside(self, p: Point, across: f64, down: f64) -> Point {
        let axis = |v: f64, low: i32, high: i32, room: f64| {
            let (low, high) = (f64::from(low) + room, f64::from(high) - room);
            if low > high { (low + high) / 2.0 } else { v.clamp(low, high) }
        };
        Point { x: axis(p.x, self.left, self.right, across), y: axis(p.y, self.top, self.bottom, down) }
    }
}

#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Screen {
    pub full: Area,
    /// Without the taskbar.
    pub work: Area,
    pub scale: f64,
    pub main: bool,
}

fn nearest(screens: &[Screen], p: Point) -> Option<Screen> {
    screens.iter().copied().min_by(|a, b| a.full.distance(p).total_cmp(&b.full.distance(p)))
}

/// A window, in real pixels.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Place {
    pub x: i32,
    pub y: i32,
    pub width: i32,
    pub height: i32,
}

#[derive(Clone, Debug, Default, PartialEq, Deserialize)]
#[serde(default)]
pub struct Figure {
    pub id: i64,
    pub cells: String,
}

/// What a game says of its ball.
#[derive(Clone, Debug, Default, PartialEq, Deserialize)]
#[serde(default)]
pub struct BallState {
    /// It can be drawn. While the game loads there is none.
    pub ready: bool,
    pub shown: bool,
    /// The player has put it away with the key.
    pub hidden: bool,
    pub turn: bool,
    pub speed: String,
    pub look: String,
    pub figure: i64,
    pub usual: i64,
    pub size: f64,
    pub alpha: f64,
    // In shares of the screen, from its upper left corner.
    pub x: f64,
    pub y: f64,
    pub w: f64,
    pub h: f64,
    pub quick: Option<Vec<Quick>>,
    /// Only when somebody else sits in it, or on a new connection.
    pub cells: Option<Figure>,
}

impl BallState {
    fn tidied(mut self) -> Self {
        self.speed = self.speed.chars().filter(|c| !c.is_control()).take(12).collect();
        self.size = prefs::tidy_size(self.size);
        self.alpha = prefs::tidy_alpha(self.alpha);
        self.quick = self.quick.map(prefs::tidy_quick);
        self
    }

    /// The middle of the ball in the window of the game.
    fn middle(&self) -> Option<Point> {
        let p = Point { x: self.x + self.w / 2.0, y: self.y + self.h / 2.0 };
        (self.w > 0.0 && self.h > 0.0 && (0.0..=1.0).contains(&p.x) && (0.0..=1.0).contains(&p.y)).then_some(p)
    }
}

/// Several things can be asked of a game at once.
#[derive(Clone, Debug, Default, PartialEq, Serialize)]
pub struct Command {
    #[serde(skip_serializing_if = "Option::is_none")]
    pub shown: Option<bool>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub look: Option<String>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub figure: Option<i64>,
    #[serde(skip_serializing_if = "BTreeMap::is_empty")]
    pub switches: BTreeMap<String, bool>,
}

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Serialize)]
#[serde(rename_all = "lowercase")]
pub enum Phase {
    /// No game.
    #[default]
    Idle,
    /// One was started, and its ball is not there yet.
    Starting,
    /// A connected game is in front.
    Inside,
    /// There are connected games, behind other windows.
    Away,
    /// A game runs whose plugin does not answer.
    Unlinked,
}

/// Everything the pages need to know.
#[derive(Clone, Debug, Default, PartialEq, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct DeskBall {
    pub phase: Phase,
    pub at_desk: bool,
    pub shown: bool,
    pub leave: Leave,
    pub in_match: bool,
    pub turn: bool,
    pub speed: String,
    pub look: String,
    pub figure: i64,
    pub usual: i64,
    pub size: f64,
    pub alpha: f64,
    pub cells: Option<Cells>,
    pub quick: Vec<Quick>,
    pub pending_switches: bool,
    pub installation_id: String,
    /// What the small window shows. The shell fills this in.
    pub panel: Option<Kind>,
}

#[derive(Clone, Debug, PartialEq, Serialize)]
pub struct Cells {
    pub id: i64,
    pub cells: String,
}

/// For the page: how the ball leans, and which way it looks.
#[derive(Clone, Copy, Debug, PartialEq, Serialize)]
pub struct Motion {
    pub moving: bool,
    /// Logical pixels in a second.
    pub vx: f64,
    /// Where on the screen it is from left to right, 0 to 1.
    pub middle: f64,
}

/// One look at the system.
#[derive(Clone, Debug, Default)]
pub struct Seen {
    pub now: u64,
    /// The process whose window is in front. None while Windows is between two of them.
    pub front: Option<u32>,
    /// That process is the chosen game, whether its plugin answers or not.
    pub front_is_game: bool,
    /// The screen that the program in front has all to itself.
    pub full: Option<Area>,
    /// Whether the chosen game runs, if that was looked up this time.
    pub running: Option<bool>,
    /// Whether the process of the connection lost last still runs.
    pub lost_alive: Option<bool>,
    /// Where games draw. A minimised window has no such place.
    pub clients: Vec<(u32, Area)>,
    pub matches: Vec<(String, bool)>,
    pub screens: Vec<Screen>,
    pub cursor: Point,
    pub held: bool,
    /// Windows is set to do without animations.
    pub still: bool,
}

/// What is to be done now.
#[derive(Debug, Default, PartialEq)]
pub struct Out {
    /// None: the window of the ball is hidden.
    pub place: Option<Place>,
    pub say: Vec<(String, Command)>,
    pub motion: Option<Motion>,
    /// It was clicked and not moved.
    pub tap: bool,
    /// It was picked up.
    pub lifted: bool,
    pub save: bool,
}

struct Game {
    id: String,
    pid: u32,
    since: u64,
    /// Its plugin has said anything of a ball.
    spoke: bool,
    state: Option<BallState>,
    heard: u64,
    /// It has had a ball once.
    ready: bool,
    in_match: bool,
    told: Option<bool>,
    told_at: u64,
    /// It has said since then that its ball is away.
    gone: bool,
    /// It has taken its ball back, although it is not in front as far as anybody knows out here.
    own: bool,
    client: Option<Area>,
}

impl Game {
    /// There is no ball in it yet, and it has said so.
    fn coming(&self) -> bool {
        self.spoke && !self.ready && self.state.is_none()
    }

    fn hidden(&self) -> bool {
        self.state.as_ref().is_some_and(|state| state.hidden)
    }

    /// Its ball was away and is back without having been asked for: the player has pressed the key, or it has waited for
    /// long enough.
    fn took_it(&self) -> bool {
        self.own || self.told == Some(false) && self.gone && self.state.as_ref().is_some_and(|state| state.shown)
    }

    fn spot(&self) -> Option<Point> {
        let (area, middle) = (self.client?, self.state.as_ref()?.middle()?);
        Some(Point { x: f64::from(area.left) + middle.x * area.width(), y: f64::from(area.top) + middle.y * area.height() })
    }

    /// How large a cell of its ball is, in real pixels.
    fn part(&self) -> Option<f64> {
        let part = self.state.as_ref()?.w * self.client?.width() / f64::from(CELLS);
        (part >= 1.0).then(|| part.min(MOST_PART))
    }
}

/// The last game whose connection ended. Its process may still be there.
struct Lost {
    pid: u32,
    at: u64,
    alive: bool,
    spot: Option<(Point, f64)>,
}

struct Start {
    began: u64,
    since: u64,
    /// A plugin is going to connect.
    plugin: bool,
    seen: bool,
    gone: Option<u64>,
}

#[derive(Default)]
struct Front {
    /// The game in front, by its process.
    now: Option<u32>,
    next: Option<(Option<u32>, u64)>,
    left: Option<u64>,
}

/// The screen that a program has to itself. What a game does with its own says nothing.
#[derive(Default)]
struct Full {
    now: Option<Area>,
    next: Option<(Option<Area>, u64)>,
}

#[derive(Debug, PartialEq)]
enum Ball {
    /// The desktop has nothing to do with it.
    Gone,
    /// In this game.
    In(String),
    /// Drawn over the ball in the game, which goes as soon as the page has painted.
    Rise { id: String, since: u64 },
    Desk,
    /// On its way to the desktop, or into a game. It started with cells of this size.
    Fly { from: Point, part: f64, to: Option<String>, since: u64 },
    /// It has arrived at the ball in the game, which is to appear now, and has since `seen` as far as the game says.
    Enter { id: String, since: u64, seen: Option<u64> },
}

enum Goal {
    Gone,
    Desk,
    Game { id: String, jump: bool },
}

struct Drag {
    cursor: Point,
    middle: Point,
    moved: bool,
}

pub struct Rules {
    pub saved: Saved,
    /// The page of the ball is there and can draw.
    page: bool,
    launching: bool,
    start: Option<Start>,
    /// A game that somebody else starts has a plugin as well.
    plugin: bool,
    listed: bool,
    /// Whether the chosen game ran when that was looked up last.
    ran: Option<bool>,
    games: Vec<Game>,
    lost: Option<Lost>,
    front: Front,
    full: Full,
    /// The connected game the player was in last.
    last: Option<String>,
    ball: Ball,
    at: Point,
    /// How large a cell is, in real pixels. In a game the ball may have another size, and it changes on the way.
    part: f64,
    drag: Option<Drag>,
    /// Where the page believes the ball to be, and since when. None while it rests.
    told_motion: Option<(f64, u64)>,
    sent: Option<(String, u64)>,
    say: Vec<(String, Command)>,
    save: bool,
}

impl Rules {
    pub fn new(mut saved: Saved) -> Self {
        // From before this was kept.
        saved.put_size = saved.put_size.or(Some(saved.desk_size()));
        Self {
            saved,
            page: false,
            launching: false,
            start: None,
            plugin: false,
            listed: false,
            ran: None,
            games: Vec::new(),
            lost: None,
            front: Front::default(),
            full: Full::default(),
            last: None,
            ball: Ball::Gone,
            at: Point::default(),
            part: 1.0,
            drag: None,
            told_motion: None,
            sent: None,
            say: Vec::new(),
            save: false,
        }
    }

    // -- What happens ------------------------------------------------------------------------------------------------

    pub fn set_page(&mut self, there: bool) {
        self.page = there;
    }

    /// A game has connected. Whether it knows of any of this shows with its first state.
    pub fn link(&mut self, id: &str, pid: u32, now: u64) {
        if self.games.iter().any(|game| game.id == id) {
            return;
        }
        // Nobody knew of it, so it has only just come up, and there is no ball in it yet.
        if self.ran.is_some() && self.phase() == Phase::Idle {
            self.expect(now);
        }
        self.ran = Some(true);
        if self.lost.as_ref().is_some_and(|lost| lost.pid == pid) {
            self.lost = None;
        }
        self.games.push(Game {
            id: id.into(), pid, since: now, spoke: false, state: None, heard: 0, ready: false, in_match: false,
            told: None, told_at: 0, gone: false, own: false, client: None,
        });
    }

    /// A game comes up that was not started from here. Its ball will be there soon, and the one on the desktop waits for
    /// it to jump in.
    fn expect(&mut self, now: u64) {
        self.start.get_or_insert(Start { began: now, since: now, plugin: true, seen: true, gone: None });
    }

    /// Another game was chosen. What was known of the last one says nothing about it.
    pub fn other_game(&mut self) {
        self.ran = None;
    }

    pub fn lose(&mut self, id: &str, now: u64) {
        let Some(index) = self.games.iter().position(|game| game.id == id) else { return };
        let game = self.games.remove(index);
        let held = matches!(&self.ball, Ball::In(at) if at == id);
        if held {
            self.ball = Ball::Gone;
        }
        // A game may have connected anew before the end of its old connection is noticed.
        if self.games.iter().all(|other| other.pid != game.pid) {
            let spot = game.spot().filter(|_| held && !game.hidden()).map(|spot| (spot, game.part().unwrap_or(self.part)));
            self.lost = Some(Lost { pid: game.pid, at: now, alive: true, spot });
        }
        self.listed = false;
        if self.last.as_deref() == Some(id) {
            self.last = None;
        }
        // Whatever it did not answer goes to another one, now or as soon as there is one.
        if self.sent.as_ref().is_some_and(|(to, _)| to == id) {
            self.sent = None;
            self.ask_pending(now);
        }
    }

    pub fn heard(&mut self, id: &str, pid: u32, state: BallState, now: u64) {
        self.link(id, pid, now);
        if let Some(game) = self.games.iter_mut().find(|game| game.id == id) {
            game.spoke = true;
        }
        // There is no ball in there yet. That is all it says, and nothing of it is to be remembered.
        if !state.ready && state.look.is_empty() {
            return;
        }
        let mut state = state.tidied();
        if let Some(figure) = state.cells.take() {
            self.save |= self.saved.keep_cells(figure.id, figure.cells);
        }
        let Some(game) = self.games.iter_mut().find(|game| game.id == id) else { return };
        let first = game.state.is_none();
        if state.ready && !game.ready {
            game.ready = true;
            self.start = None;
        }
        if game.told == Some(false) {
            game.gone |= !state.shown;
            game.own |= state.shown && now > game.told_at + KEEPS_MS;
        }
        game.state = Some(state);
        game.heard = now;
        self.confirm(id);
        if self.current().is_some_and(|game| game.id == id) {
            self.adopt();
        }
        if first && self.sent.is_none() && !self.saved.pending.is_empty() {
            self.ask_pending(now);
        }
    }

    /// The main window starts a game, has started it, or could not. Without a `plugin` nothing will ever connect, but it
    /// may still be on its way while the launcher is at work. What was said last counts.
    pub fn report(&mut self, launching: bool, failed: bool, plugin: bool, now: u64) {
        if launching && !self.launching {
            self.start = Some(Start { began: now, since: now, plugin, seen: false, gone: None });
        } else if !launching && self.launching {
            // The launcher is through with its part. From here the game has the time for itself.
            if let Some(start) = &mut self.start {
                (start.since, start.gone) = (now, None);
            }
        }
        if !launching && failed {
            self.start = None;
        }
        self.plugin = plugin;
        if let Some(start) = &mut self.start {
            start.plugin = plugin;
        }
        self.launching = launching;
    }

    pub fn settings(&mut self, shown: Option<bool>, leave: Option<Leave>) {
        let before = (self.saved.shown, self.saved.leave);
        self.saved.shown = shown.unwrap_or(before.0);
        self.saved.leave = leave.unwrap_or(before.1);
        self.save |= before != (self.saved.shown, self.saved.leave);
    }

    /// In logical pixels. From then on the ball on the desktop does not follow the one in the game.
    pub fn resize(&mut self, size: f64) {
        let size = Some(prefs::tidy_size(size));
        self.save |= self.saved.own_size != size;
        self.saved.own_size = size;
    }

    pub fn flip(&mut self, id: &str, on: bool, now: u64) {
        let Some(known) = self.saved.quick.iter().find(|one| one.id == id).map(|one| one.on) else { return };
        if known == on && self.linked().is_none() {
            self.saved.pending.switches.remove(id);
        } else {
            self.saved.pending.switches.insert(id.into(), on);
        }
        self.ask(Command { switches: [(id.to_owned(), on)].into(), ..Command::default() }, now);
    }

    pub fn look(&mut self, look: &str, now: u64) {
        if !prefs::is_look(look) {
            return;
        }
        self.saved.pending.look = (self.linked().is_some() || self.saved.look != look).then(|| look.to_owned());
        self.ask(Command { look: Some(look.into()), ..Command::default() }, now);
    }

    /// 0 is the character that is played most.
    pub fn figure(&mut self, id: i64, now: u64) {
        if !(0..=i64::from(i32::MAX)).contains(&id) {
            return;
        }
        self.saved.pending.figure = (self.linked().is_some() || self.saved.figure != id).then_some(id);
        self.ask(Command { figure: Some(id), ..Command::default() }, now);
    }

    /// What the plugin has saved counts as long as no game can tell.
    pub fn found(&mut self, found: Found) {
        if self.linked().is_some() {
            return;
        }
        let before = self.saved.clone();
        self.saved.look = found.look;
        self.saved.figure = found.figure;
        self.saved.usual = found.usual;
        self.saved.size = found.size;
        self.saved.alpha = found.alpha;
        for one in &mut self.saved.quick {
            if let Some((_, on)) = found.switches.iter().find(|(id, _)| *id == one.id) {
                one.on = *on;
            }
        }
        self.save |= before != self.saved;
    }

    /// The left button went down on the ball.
    pub fn grab(&mut self, cursor: Point) -> bool {
        if self.ball != Ball::Desk || self.drag.is_some() {
            return false;
        }
        self.drag = Some(Drag { cursor, middle: self.at, moved: false });
        true
    }

    // -- What is asked for -------------------------------------------------------------------------------------------

    /// How long to sleep before the next look.
    pub fn wait(&self, now: u64) -> u64 {
        if self.moving() {
            return MOVING_TICK;
        }
        let usual = if self.phase() == Phase::Idle { IDLE_TICK } else { TICK };
        let front = self.front.next.map(|(next, since)| since + settled_after(next));
        let full = self.full.next.map(|(_, since)| since + AWAY_MS);
        // While the screen is locked nobody is in front for hours, and nothing gets settled.
        front.into_iter().chain(full).filter(|at| now < at + TICK).fold(usual, |wait, at| wait.min(at.saturating_sub(now).max(10)))
    }

    /// There is no time for anything slow now.
    pub fn moving(&self) -> bool {
        self.drag.is_some() || matches!(self.ball, Ball::Rise { .. } | Ball::Fly { .. } | Ball::Enter { .. })
    }

    pub fn dragged(&self) -> bool {
        self.drag.is_some()
    }

    /// It rests on the desktop, so that something can open beside it.
    pub fn resting(&self) -> bool {
        self.ball == Ball::Desk
    }

    /// The pointer is in the window of the ball, but not on the ball.
    pub fn on_edge(&self, cursor: Point, screens: &[Screen]) -> bool {
        let Some(Place { x, y, width, .. }) = self.place(screens).filter(|_| self.resting() && self.drag.is_none()) else { return false };
        let within = |room: i32| {
            let on = |v: f64, low: i32| v >= f64::from(low + room) && v < f64::from(low + width - room);
            on(cursor.x, x) && on(cursor.y, y)
        };
        within(0) && !within(width / SPAN * ROOM)
    }

    pub fn linked(&self) -> Option<&str> {
        self.current().map(|game| game.id.as_str())
    }

    pub fn games(&self) -> impl Iterator<Item = (&str, u32)> {
        self.games.iter().map(|game| (game.id.as_str(), game.pid))
    }

    pub fn lost_pid(&self) -> Option<u32> {
        self.lost.as_ref().filter(|lost| lost.alive).map(|lost| lost.pid)
    }

    /// The process to go back to, as far as it is known in here.
    pub fn back_to(&self) -> Option<u32> {
        self.current().or(self.games.last()).map(|game| game.pid).or_else(|| self.lost_pid())
    }

    /// As it goes to disk. What a game was told already does not have to be told again.
    pub fn for_disk(&self) -> Saved {
        let mut saved = self.saved.clone();
        if self.sent.is_some() {
            saved.pending = Default::default();
        }
        saved
    }

    pub fn phase(&self) -> Phase {
        if self.games.iter().any(|game| game.ready) {
            return if self.front_game().is_some() { Phase::Inside } else { Phase::Away };
        }
        if self.start.is_some() {
            Phase::Starting
        } else if self.listed || !self.games.is_empty() || self.lost_pid().is_some() {
            Phase::Unlinked
        } else {
            Phase::Idle
        }
    }

    pub fn view(&self, installation: &str) -> DeskBall {
        let phase = self.phase();
        let game = self.current();
        let state = game.and_then(|game| game.state.as_ref());
        let pending = &self.saved.pending;
        let figure = pending.figure.unwrap_or(self.saved.figure);
        let sits = if figure > 0 { figure } else { self.saved.usual };
        let mut quick = self.saved.quick.clone();
        for one in &mut quick {
            one.on = pending.switches.get(&one.id).copied().unwrap_or(one.on);
        }
        DeskBall {
            phase,
            at_desk: matches!(self.ball, Ball::Rise { .. } | Ball::Desk | Ball::Fly { .. } | Ball::Enter { .. }),
            shown: self.saved.shown,
            leave: self.saved.leave,
            in_match: game.is_some_and(|game| game.in_match),
            turn: phase == Phase::Away && state.is_some_and(|state| state.turn),
            speed: state.map(|state| state.speed.clone()).unwrap_or_default(),
            look: pending.look.clone().unwrap_or_else(|| self.saved.look.clone()),
            figure,
            usual: self.saved.usual,
            size: self.saved.desk_size(),
            alpha: self.saved.alpha,
            cells: self.saved.cells.get(&sits.to_string()).map(|cells| Cells { id: sits, cells: cells.clone() }),
            quick,
            pending_switches: !pending.switches.is_empty() && game.is_none(),
            installation_id: installation.into(),
            panel: None,
        }
    }

    /// The box of the ball itself, without the room around it, and the screen it is on.
    pub fn box_of(&self, screens: &[Screen]) -> Option<(Point, f64, Screen)> {
        let screen = nearest(screens, self.at)?;
        Some((self.at, f64::from(CELLS * self.part(screen)), screen))
    }

    // -- One step ----------------------------------------------------------------------------------------------------

    pub fn step(&mut self, seen: &Seen) -> Out {
        let now = seen.now;
        self.take_in(seen);
        self.settle_front(seen);
        self.settle_full(seen);
        self.settle_start(seen);
        if self.sent.as_ref().is_some_and(|(_, at)| now >= at + CONFIRM_MS) {
            // The game keeps something else. What it says counts.
            self.sent = None;
            self.saved.pending = Default::default();
            self.save = true;
        }

        let mut out = Out::default();
        if !self.saved.shown || !self.page {
            self.drag = None;
        }
        if self.drag.is_some() {
            self.carry(seen, &mut out);
        }
        if self.drag.is_none() {
            self.decide(seen);
            self.advance(seen);
        }
        self.tell(now);
        out.motion = self.motion(seen);
        out.place = self.place(&seen.screens);
        out.say = std::mem::take(&mut self.say);
        out.save |= std::mem::take(&mut self.save);
        out
    }

    fn take_in(&mut self, seen: &Seen) {
        if let (Some(lost), Some(alive)) = (self.lost.as_mut(), seen.lost_alive) {
            lost.alive = alive;
        }
        if self.lost.as_ref().is_some_and(|lost| !lost.alive && seen.now >= lost.at + LOST_MS) {
            self.lost = None;
        }
        if let Some(running) = seen.running {
            self.listed = running;
            if running && self.plugin && self.ran == Some(false) {
                self.expect(seen.now);
            }
            self.ran = Some(running);
        }
        for game in &mut self.games {
            if let Some((_, area)) = seen.clients.iter().find(|(pid, _)| *pid == game.pid) {
                game.client = Some(*area);
            }
            if let Some((_, in_match)) = seen.matches.iter().find(|(id, _)| *id == game.id) {
                game.in_match = *in_match;
            }
        }
    }

    fn is_game(&self, seen: &Seen, pid: u32) -> bool {
        seen.front_is_game
            || self.games.iter().any(|game| game.pid == pid)
            || self.lost.as_ref().is_some_and(|lost| lost.pid == pid)
    }

    fn settle_front(&mut self, seen: &Seen) {
        // Between two windows nobody is in front. That says nothing about where the player is going.
        let Some(pid) = seen.front else { return };
        let next = self.is_game(seen, pid).then_some(pid);
        if next == self.front.now {
            self.front.next = None;
        } else {
            let since = match self.front.next {
                Some((one, since)) if one == next => since,
                _ => seen.now,
            };
            self.front.next = Some((next, since));
            if seen.now >= since + settled_after(next) {
                self.front.now = next;
                self.front.next = None;
                if next.is_none() {
                    self.front.left = Some(seen.now);
                }
                for game in &mut self.games {
                    game.own = false;
                }
            }
        }
        let here = self.games.iter().rev().find(|game| Some(game.pid) == self.front.now && game.state.is_some()).map(|game| game.id.clone());
        if here.is_some() && here != self.last {
            self.last = here;
            self.adopt();
        }
    }

    fn settle_full(&mut self, seen: &Seen) {
        let Some(pid) = seen.front else { return };
        let next = seen.full.filter(|_| !self.is_game(seen, pid));
        if next == self.full.now {
            self.full.next = None;
            return;
        }
        let since = match self.full.next {
            Some((one, since)) if one == next => since,
            _ => seen.now,
        };
        self.full.next = Some((next, since));
        if seen.now >= since + AWAY_MS {
            (self.full.now, self.full.next) = (next, None);
        }
    }

    fn settle_start(&mut self, seen: &Seen) {
        let now = seen.now;
        let linked = !self.games.is_empty();
        let launching = self.launching;
        // It says itself that its ball is on its way. That counts as long as it is so, whatever else is heard.
        let coming = self.games.iter().any(Game::coming);
        if coming && self.games.iter().all(|game| !game.ready) {
            self.expect(now);
        }
        let Some(start) = self.start.as_mut() else { return };
        let runs = linked || seen.running == Some(true);
        let old = |game: &Game| !game.spoke && game.since >= start.began && now >= game.since + SILENT_MS;
        if runs && !start.plugin && !coming || self.games.iter().any(old) {
            self.start = None;
            return;
        }
        if runs {
            start.seen = true;
            start.gone = None;
        } else if seen.running == Some(false) {
            let gone = *start.gone.get_or_insert(now);
            let patience = if start.seen { Some(GONE_MS) } else { (!launching).then_some(NO_GAME_MS) };
            if patience.is_some_and(|patience| now >= gone + patience) {
                self.start = None;
                return;
            }
        }
        // Before that the launcher may have a plugin to download, and nobody knows how long that takes. And a plugin that
        // says that it has no ball yet is waited for as long as it takes.
        if launching && !start.seen || self.games.iter().any(|game| game.spoke && !game.ready) {
            start.since = now;
        }
        if now >= start.since + START_MS {
            self.start = None;
        }
    }

    fn front_game(&self) -> Option<&Game> {
        self.games.iter().rev().find(|game| game.ready && Some(game.pid) == self.front.now)
    }

    /// The game that is meant when nobody says which one: the last one in front, or else the newest.
    fn current(&self) -> Option<&Game> {
        let known = |game: &&Game| game.state.is_some();
        self.games.iter().filter(known).find(|game| Some(&game.id) == self.last.as_ref()).or_else(|| self.games.iter().rev().find(known))
    }

    /// Another program has the whole screen where the ball rests.
    fn covered(&self, screens: &[Screen]) -> bool {
        self.full.now.is_some_and(|full| {
            self.home(screens).and_then(|home| nearest(screens, home)).is_some_and(|screen| screen.full == full)
        })
    }

    fn goal(&self, screens: &[Screen]) -> Goal {
        if !self.saved.shown || !self.page {
            return Goal::Gone;
        }
        match self.phase() {
            // That may be the game itself.
            Phase::Starting => Goal::Desk,
            Phase::Idle if self.covered(screens) => Goal::Gone,
            Phase::Idle => Goal::Desk,
            Phase::Inside => match self.front_game() {
                Some(game) => Goal::Game { id: game.id.clone(), jump: !game.hidden() && game.spot().is_some() },
                None => Goal::Gone,
            },
            // A game without the plugin has a ball of its own, or the player does not want any.
            Phase::Unlinked | Phase::Away if self.front.now.is_some() => Goal::Gone,
            Phase::Unlinked if self.covered(screens) => Goal::Gone,
            Phase::Unlinked => Goal::Desk,
            Phase::Away => match self.games.iter().find(|game| game.own).or(self.current()) {
                Some(game) if game.own => Goal::Game { id: game.id.clone(), jump: false },
                Some(game) if game.hidden() => Goal::Gone,
                Some(game) if self.saved.leave == Leave::Game => Goal::Game { id: game.id.clone(), jump: false },
                // Something that waits for the player is worth it.
                game if self.covered(screens) && !game.and_then(|game| game.state.as_ref()).is_some_and(|state| state.turn) => Goal::Gone,
                _ => Goal::Desk,
            },
        }
    }

    fn decide(&mut self, seen: &Seen) {
        let now = seen.now;
        let goal = self.goal(&seen.screens);
        let took_it = matches!(&goal, Goal::Game { id, .. } if self.games.iter().any(|game| game.id == *id && game.took_it()));
        let fly = |from: Point, part: f64, to: Option<String>| Ball::Fly { from, part, to, since: now };
        let ball = std::mem::replace(&mut self.ball, Ball::Gone);
        self.ball = match (goal, ball) {
            (Goal::Gone, _) => Ball::Gone,

            (Goal::Desk, ball @ (Ball::Desk | Ball::Fly { to: None, .. })) => ball,
            (Goal::Desk, ball @ Ball::Rise { since, .. }) if now < since + PAINT_MS => ball,
            (Goal::Desk, Ball::Rise { .. } | Ball::Fly { .. } | Ball::Enter { .. }) if !seen.still => fly(self.at, self.part, None),
            (Goal::Desk, Ball::In(id)) => {
                let just = self.front.left.is_some_and(|left| now <= left + JUST_LEFT_MS);
                let spot = self.games.iter().find(|game| game.id == id).and_then(Game::spot);
                match spot.filter(|_| just && !seen.still) {
                    Some(spot) => {
                        self.at = spot;
                        Ball::Rise { id, since: now }
                    }
                    None => Ball::Desk,
                }
            }
            (Goal::Desk, Ball::Gone) => match self.lost.as_mut().and_then(|lost| lost.spot.take().filter(|_| now < lost.at + LOST_MS)) {
                Some((spot, part)) if !seen.still => {
                    self.at = spot;
                    fly(spot, part, None)
                }
                _ => Ball::Desk,
            },
            (Goal::Desk, _) => Ball::Desk,

            (Goal::Game { id, .. }, _) if took_it => Ball::In(id),
            (Goal::Game { id, .. }, Ball::In(_) | Ball::Gone | Ball::Rise { .. }) => Ball::In(id),
            (Goal::Game { id, .. }, Ball::Fly { from, part, to: Some(to), since }) if to == id => Ball::Fly { from, part, to: Some(to), since },
            (Goal::Game { id, .. }, Ball::Enter { id: at, since, seen }) if at == id => {
                let answered = self.games.iter().any(|game| {
                    game.id == id && game.heard > game.told_at && game.state.as_ref().is_some_and(|state| state.shown)
                });
                let seen = seen.or(answered.then_some(now));
                let drawn = seen.is_some_and(|seen| now >= seen + DRAWN_MS);
                if drawn || now >= since + ANSWER_MS { Ball::In(id) } else { Ball::Enter { id, since, seen } }
            }
            (Goal::Game { id, jump: true }, _) if !seen.still => fly(self.at, self.part, Some(id)),
            (Goal::Game { id, .. }, _) => Ball::Enter { id, since: now, seen: None },
        };
    }

    fn advance(&mut self, seen: &Seen) {
        if let Ball::Fly { from, part, to, since } = &self.ball {
            let game = to.as_ref().and_then(|id| self.games.iter().find(|game| game.id == *id));
            let target = match to {
                Some(_) => game.and_then(Game::spot),
                None => self.home(&seen.screens),
            };
            let target = target.unwrap_or(*from);
            let last = game.and_then(Game::part).or_else(|| nearest(&seen.screens, target).map(|screen| f64::from(self.part(screen)))).unwrap_or(*part);
            let half = f64::from(CELLS) * part.max(last) / 2.0;
            match flight(*from, target, seen.now.saturating_sub(*since), &seen.screens, half) {
                Some((at, t)) => (self.at, self.part) = (at, part + (last - part) * t),
                None => {
                    (self.at, self.part) = (target, last);
                    self.ball = match to {
                        Some(id) => Ball::Enter { id: id.clone(), since: seen.now, seen: None },
                        None => Ball::Desk,
                    };
                }
            }
        }
        if self.ball == Ball::Desk {
            // The resolution, the taskbar or the number of screens may have changed.
            self.at = self.home(&seen.screens).unwrap_or(self.at);
        }
        // On its way it has the size it has there.
        let game = match &self.ball {
            Ball::Fly { .. } => return,
            Ball::Rise { id, .. } | Ball::Enter { id, .. } => self.games.iter().find(|game| game.id == *id).and_then(Game::part),
            _ => None,
        };
        self.part = game.or_else(|| nearest(&seen.screens, self.at).map(|screen| f64::from(self.part(screen)))).unwrap_or(self.part);
    }

    /// The ball follows the pointer.
    fn carry(&mut self, seen: &Seen, out: &mut Out) {
        let Some(drag) = self.drag.as_mut() else { return };
        let by = Point { x: seen.cursor.x - drag.cursor.x, y: seen.cursor.y - drag.cursor.y };
        let scale = nearest(&seen.screens, drag.middle).map_or(1.0, |screen| screen.scale);
        if !drag.moved && by.x.hypot(by.y) > SLIP * scale {
            drag.moved = true;
            out.lifted = true;
        }
        if drag.moved {
            self.at = Point { x: drag.middle.x + by.x, y: drag.middle.y + by.y };
        }
        if seen.held {
            return;
        }
        if drag.moved {
            (self.saved.x, self.saved.y) = (Some(self.at.x), Some(self.at.y));
            self.saved.put_size = Some(self.saved.desk_size());
            if let Some(home) = self.home(&seen.screens) {
                (self.saved.x, self.saved.y) = (Some(home.x), Some(home.y));
            }
            self.save = true;
        } else {
            out.tap = true;
        }
        self.drag = None;
    }

    /// Each game shows its ball or does not.
    fn tell(&mut self, now: u64) {
        let desk = self.saved.shown && self.page;
        for game in self.games.iter_mut().filter(|game| game.state.is_some()) {
            let shown = if !desk {
                true
            } else if Some(game.pid) == self.front.now {
                // It waits until the one on the desktop has arrived.
                !matches!(self.ball, Ball::Desk | Ball::Fly { .. })
            } else {
                self.saved.leave == Leave::Game || game.own || matches!(&self.ball, Ball::Rise { id, .. } if *id == game.id)
            };
            if game.told != Some(shown) {
                (game.told, game.told_at, game.gone) = (Some(shown), now, false);
                say(&mut self.say, &game.id, Command { shown: Some(shown), ..Command::default() });
            }
        }
    }

    fn motion(&mut self, seen: &Seen) -> Option<Motion> {
        let moving = matches!(self.ball, Ball::Fly { .. }) || self.drag.as_ref().is_some_and(|drag| drag.moved);
        let screen = nearest(&seen.screens, self.at)?;
        let middle = ((self.at.x - f64::from(screen.full.left)) / screen.full.width().max(1.0)).clamp(0.0, 1.0);
        if !moving {
            return self.told_motion.take().map(|_| Motion { moving, vx: 0.0, middle });
        }
        let vx = match self.told_motion {
            Some((_, at)) if seen.now < at + MOTION_MS => return None,
            Some((x, at)) => (self.at.x - x) / screen.scale / (seen.now - at) as f64 * 1000.0,
            None => 0.0,
        };
        self.told_motion = Some((self.at.x, seen.now));
        Some(Motion { moving, vx, middle })
    }

    fn place(&self, screens: &[Screen]) -> Option<Place> {
        if matches!(self.ball, Ball::Gone | Ball::In(_)) {
            return None;
        }
        let part = match self.ball {
            // The screen may have changed since.
            Ball::Desk => self.part(nearest(screens, self.at)?),
            _ => self.part.round() as i32,
        };
        let side = SPAN * part.max(1);
        let corner = |middle: f64| (middle - f64::from(side) / 2.0).round() as i32;
        Some(Place { x: corner(self.at.x), y: corner(self.at.y), width: side, height: side })
    }

    fn part(&self, screen: Screen) -> i32 {
        part_of(self.saved.desk_size(), screen)
    }

    /// Where the ball rests: where the player has put it, or on the taskbar at the right. With another size than it had
    /// then, it still touches the edges of the screen it touched, so that it does not float above the taskbar. What the
    /// player chose stays as it is: back at the old size, or with the old screen, it is where it was.
    fn home(&self, screens: &[Screen]) -> Option<Point> {
        let size = self.saved.desk_size();
        let (Some(x), Some(y)) = (self.saved.x, self.saved.y) else {
            let screen = *screens.iter().find(|screen| screen.main).or(screens.first())?;
            let (room, half) = (free(screen), half_of(size, screen));
            let want = Point { x: f64::from(room.right) - FROM_RIGHT * screen.scale - half, y: f64::from(room.bottom) - half };
            return Some(room.inside(want, half, half));
        };
        let screen = nearest(screens, Point { x, y })?;
        let (room, half) = (free(screen), half_of(size, screen));
        let old = half_of(self.saved.put_size.unwrap_or(size), screen);
        let put = room.inside(Point { x, y }, old, old);
        let axis = |v: f64, low: i32, high: i32| {
            if v + old >= f64::from(high) - 1.0 {
                f64::from(high) - half
            } else if v - old <= f64::from(low) + 1.0 {
                f64::from(low) + half
            } else {
                v
            }
        };
        Some(room.inside(Point { x: axis(put.x, room.left, room.right), y: axis(put.y, room.top, room.bottom) }, half, half))
    }

    // -- Look, figure and switches -----------------------------------------------------------------------------------

    fn ask(&mut self, command: Command, now: u64) {
        if let Some(id) = self.linked().map(str::to_owned) {
            say(&mut self.say, &id, command);
            self.sent = Some((id, now));
        }
        self.save = true;
    }

    fn ask_pending(&mut self, now: u64) {
        let pending = self.saved.pending.clone();
        self.ask(Command { shown: None, look: pending.look, figure: pending.figure, switches: pending.switches }, now);
    }

    fn confirm(&mut self, id: &str) {
        if self.sent.as_ref().is_none_or(|(to, _)| to != id) {
            return;
        }
        let Some(state) = self.games.iter().find(|game| game.id == id).and_then(|game| game.state.as_ref()) else { return };
        let pending = &mut self.saved.pending;
        pending.look.take_if(|look| *look == state.look);
        pending.figure.take_if(|figure| *figure == state.figure);
        if let Some(quick) = &state.quick {
            pending.switches.retain(|id, on| !quick.iter().any(|one| one.id == *id && one.on == *on));
        }
        if pending.is_empty() {
            self.sent = None;
        }
    }

    /// What the game says is what is remembered.
    fn adopt(&mut self) {
        let Some(state) = self.current().and_then(|game| game.state.clone()) else { return };
        let saved = &mut self.saved;
        let before = (saved.look.clone(), saved.figure, saved.usual, saved.size, saved.alpha, saved.quick.clone());
        if prefs::is_look(&state.look) {
            saved.look = state.look;
        }
        saved.figure = state.figure.max(0);
        saved.usual = if state.usual > 0 { state.usual } else { saved.usual };
        (saved.size, saved.alpha) = (state.size, state.alpha);
        if let Some(quick) = state.quick {
            saved.quick = quick;
        }
        self.save |= before != (saved.look.clone(), saved.figure, saved.usual, saved.size, saved.alpha, saved.quick.clone());
    }
}

fn settled_after(next: Option<u32>) -> u64 {
    if next.is_some() { BACK_MS } else { AWAY_MS }
}

/// One message for everything that is asked of a game in the same step.
fn say(all: &mut Vec<(String, Command)>, id: &str, more: Command) {
    let index = all.iter().position(|(to, _)| to == id).unwrap_or_else(|| {
        all.push((id.into(), Command::default()));
        all.len() - 1
    });
    let one = &mut all[index].1;
    one.shown = more.shown.or(one.shown);
    one.look = more.look.or(one.look.take());
    one.figure = more.figure.or(one.figure);
    one.switches.extend(more.switches);
}

/// How large a cell is on this screen, in real pixels.
fn part_of(size: f64, screen: Screen) -> i32 {
    ((size * screen.scale / f64::from(CELLS)).round() as i32).max(1)
}

fn half_of(size: f64, screen: Screen) -> f64 {
    f64::from(CELLS * part_of(size, screen)) / 2.0
}

/// Where the ball may rest.
fn free(screen: Screen) -> Area {
    let mut room = screen.work;
    if room.bottom == screen.full.bottom {
        room.bottom -= (FREE * screen.scale).round() as i32;
    }
    room
}

/// Where the ball is after so many milliseconds of its jump, and how much of the time has passed, 0 to 1. None once it
/// has arrived.
fn flight(from: Point, to: Point, passed: u64, screens: &[Screen], half: f64) -> Option<(Point, f64)> {
    let scale = nearest(screens, to).map_or(1.0, |screen| screen.scale);
    let length = 560.0 + ((to.x - from.x).hypot(to.y - from.y) / scale / 4.0).min(260.0);
    let t = passed as f64 / length;
    if t >= 1.0 {
        return None;
    }
    let line = |t: f64| {
        let eased = if t < 0.5 { 2.0 * t * t } else { 1.0 - 2.0 * (1.0 - t) * (1.0 - t) };
        Point { x: from.x + (to.x - from.x) * eased, y: from.y + (to.y - from.y) * eased }
    };
    let bow = |t: f64| (std::f64::consts::PI * t).sin();
    // As high as it may, but never out of the screen at the top.
    let most = (60.0 + (to.x - from.x).abs() / scale / 4.0).min(170.0) * scale;
    let height = (1..32).map(|i| f64::from(i) / 32.0).fold(most, |height, t| {
        let at = line(t);
        nearest(screens, at).map_or(height, |screen| height.min((at.y - half - f64::from(screen.full.top)) / bow(t)))
    });
    let at = line(t);
    Some((Point { x: at.x, y: at.y - bow(t) * height.max(0.0) }, t))
}

// -- The small window ------------------------------------------------------------------------------------------------

/// What it can hold.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "lowercase")]
pub enum Kind {
    Tip,
    Menu,
    Picker,
}

impl Kind {
    /// It takes the keyboard, and closes once the player goes elsewhere.
    pub fn takes_focus(self) -> bool {
        self != Self::Tip
    }
}

/// Where the small window belongs. `width` and `height` are logical.
pub fn beside(kind: Kind, width: f64, height: f64, ball: Point, side: f64, screen: Screen) -> Place {
    const APART: f64 = 14.0;
    const EDGE: f64 = 6.0;
    const KEEP: f64 = 8.0;
    let Screen { work, scale, .. } = screen;
    let size = |v: f64, most: f64| (if v.is_finite() { v * scale } else { 1.0 }).clamp(1.0, most.max(1.0)).ceil();
    let (width, height) = (size(width, work.width()), size(height, work.height()));
    let half = side / 2.0;
    let left = ball.x - half - APART * scale - width;
    let middle = match kind {
        Kind::Picker => Point { x: f64::from(work.left) + work.width() / 2.0, y: f64::from(work.top) + work.height() / 2.0 },
        _ => Point {
            x: width / 2.0 + if left >= f64::from(work.left) + EDGE * scale { left } else { ball.x + half + APART * scale },
            y: if kind == Kind::Tip { ball.y } else { ball.y - half + height / 2.0 },
        },
    };
    let keep = if kind == Kind::Picker { 0.0 } else { KEEP * scale };
    let middle = work.inside(middle, width / 2.0 + keep, height / 2.0 + keep);
    Place {
        x: (middle.x - width / 2.0).round() as i32,
        y: (middle.y - height / 2.0).round() as i32,
        width: width as i32,
        height: height as i32,
    }
}

/// A click on the ball that closes the small window must not open it again.
#[derive(Default)]
pub struct Latch {
    closed: Option<u64>,
    closing: bool,
    until: u64,
}

impl Latch {
    const JUST_MS: u64 = 250;
    const ANSWER_MS: u64 = 400;

    /// The player went elsewhere, and the window closed by itself.
    pub fn closed(&mut self, now: u64) {
        self.closed = Some(now);
    }

    pub fn grabbed(&mut self, open: bool, now: u64) {
        self.closing = open || self.closed.is_some_and(|at| now <= at + Self::JUST_MS);
        self.until = 0;
    }

    /// Whether this click only closes the small window.
    pub fn tapped(&mut self, now: u64) -> bool {
        let closes = std::mem::take(&mut self.closing);
        if closes {
            self.until = now + Self::ANSWER_MS;
        }
        closes
    }

    /// Whether the menu may open now.
    pub fn opens(&mut self, now: u64) -> bool {
        now >= std::mem::take(&mut self.until)
    }
}

#[cfg(test)]
#[path = "rules_tests.rs"]
mod tests;
