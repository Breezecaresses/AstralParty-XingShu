use super::*;

const HUB: u32 = 1;
const OTHER: u32 = 2;
const GAME: u32 = 100;
const SECOND: u32 = 200;

fn main_screen() -> Screen {
    Screen {
        full: Area { left: 0, top: 0, right: 1920, bottom: 1080 },
        work: Area { left: 0, top: 0, right: 1920, bottom: 1040 },
        scale: 1.0,
        main: true,
    }
}

/// To the right of the main one, with everything twice as large.
fn side_screen() -> Screen {
    Screen {
        full: Area { left: 1920, top: 0, right: 5760, bottom: 2160 },
        work: Area { left: 1920, top: 0, right: 5760, bottom: 2080 },
        scale: 2.0,
        main: false,
    }
}

fn state() -> BallState {
    BallState {
        ready: true, shown: true, speed: "1".into(), look: "ufo".into(), usual: 102, size: 64.0, alpha: 1.0,
        x: 0.9, y: 0.4, w: 0.05, h: 0.1,
        ..BallState::default()
    }
}

/// Where the ball of `state` is, in a game that fills the main screen.
const IN_GAME: Point = Point { x: 1776.0, y: 486.0 };

/// The rules with a computer around them.
struct Desk {
    rules: Rules,
    seen: Seen,
    place: Option<Place>,
    said: Vec<(u64, String, Command)>,
    saves: usize,
    taps: usize,
    motions: Vec<Motion>,
}

impl Desk {
    fn with(saved: Saved) -> Self {
        let mut rules = Rules::new(saved);
        rules.set_page(true);
        let seen = Seen { now: 10_000, front: Some(HUB), screens: vec![main_screen(), side_screen()], running: Some(false), ..Seen::default() };
        let mut desk = Self { rules, seen, place: None, said: Vec::new(), saves: 0, taps: 0, motions: Vec::new() };
        desk.step();
        desk
    }

    fn new() -> Self {
        Self::with(Saved::default())
    }

    fn step(&mut self) -> Out {
        let mut out = self.rules.step(&self.seen);
        let now = self.seen.now;
        self.place = out.place;
        self.said.extend(out.say.drain(..).map(|(id, command)| (now, id, command)));
        self.saves += usize::from(out.save);
        self.taps += usize::from(out.tap);
        self.motions.extend(out.motion);
        out
    }

    /// Lets time pass, as the thread would.
    fn pass(&mut self, ms: u64) {
        let end = self.seen.now + ms;
        while self.seen.now < end {
            self.seen.now += self.rules.wait(self.seen.now).clamp(1, end - self.seen.now);
            self.step();
        }
    }

    fn front(&mut self, pid: Option<u32>) {
        self.seen.front = pid;
        self.step();
    }

    fn link(&mut self, id: &str, pid: u32) {
        self.seen.running = None;
        self.seen.clients.push((pid, main_screen().full));
        self.rules.link(id, pid, self.seen.now);
        self.step();
    }

    fn hear(&mut self, id: &str, pid: u32, state: BallState) {
        self.rules.heard(id, pid, state, self.seen.now);
        self.step();
    }

    /// A game that is connected and in front, with the ball in it.
    fn playing() -> Self {
        let mut desk = Self::new();
        desk.front(Some(GAME));
        desk.link("a", GAME);
        desk.pass(1_000);
        desk.hear("a", GAME, state());
        desk.pass(3_000);
        assert_eq!((desk.rules.phase(), desk.place), (Phase::Inside, None));
        desk.said.clear();
        desk.saves = 0;
        desk.motions.clear();
        desk
    }

    fn shown(&self, id: &str) -> Vec<bool> {
        self.said.iter().filter(|(_, to, _)| to == id).filter_map(|(_, _, command)| command.shown).collect()
    }

    fn at_desk(&self) -> bool {
        let view = self.rules.view("x");
        assert_eq!(view.at_desk, self.place.is_some());
        view.at_desk
    }

    fn middle(&self) -> Point {
        let place = self.place.expect("the ball is on the desktop");
        Point { x: f64::from(place.x) + f64::from(place.width) / 2.0, y: f64::from(place.y) + f64::from(place.height) / 2.0 }
    }

    fn near(&self, at: Point, by: f64) -> bool {
        let middle = self.middle();
        (middle.x - at.x).hypot(middle.y - at.y) <= by
    }
}

// -- Where it rests --------------------------------------------------------------------------------------------------

#[test]
fn the_window_is_made_of_whole_cells_and_sits_on_the_taskbar() {
    let desk = Desk::new();
    // 64 / 21 is 3, so the ball is 63 wide and the window 87.
    assert_eq!(desk.place, Some(Place { x: 1920 - 44 - 63 - 12, y: 1040 - 63 - 12, width: 87, height: 87 }));
    assert_eq!(desk.rules.phase(), Phase::Idle);
    assert!(desk.at_desk() && desk.said.is_empty() && desk.saves == 0);
}

#[test]
fn nothing_shows_before_the_page_can_draw() {
    let mut desk = Desk::new();
    desk.rules.set_page(false);
    desk.pass(1_000);
    assert!(!desk.at_desk());
    desk.rules.set_page(true);
    desk.step();
    assert!(desk.at_desk());
}

#[test]
fn a_taskbar_or_a_screen_that_changes_takes_it_along() {
    let mut desk = Desk::new();
    desk.seen.screens[0].work.bottom = 1000;
    desk.pass(1_000);
    assert_eq!(desk.place.unwrap().y + 87 - 12, 1000);

    // It was put on the other screen, and that one is unplugged and comes back.
    desk.rules.saved.x = Some(3000.0);
    desk.rules.saved.y = Some(1000.0);
    desk.pass(1_000);
    assert_eq!(desk.place.unwrap().width, 29 * 6);
    desk.seen.screens.truncate(1);
    desk.pass(1_000);
    assert!(desk.near(Point { x: 1920.0 - 31.5, y: 1000.0 - 31.5 }, 1.0), "{:?}", desk.place);
    desk.seen.screens.push(side_screen());
    desk.pass(1_000);
    assert!(desk.near(Point { x: 3000.0, y: 1000.0 }, 1.0));

    // Without any screen, while they change, it stays.
    desk.seen.screens.clear();
    desk.step();
    desk.seen.screens.push(main_screen());
    desk.pass(1_000);
    assert!(desk.at_desk());
}

#[test]
fn without_a_taskbar_the_edge_of_the_screen_stays_free() {
    let mut desk = Desk::new();
    for (index, free) in [(0, 2), (1, 4)] {
        let screen = &mut desk.seen.screens[index];
        screen.work.bottom = screen.full.bottom;
        let (bottom, x) = (screen.full.bottom, f64::from(screen.full.left) + 400.0);
        // Where it rests by itself, and where it was dropped.
        for at in [None, Some(f64::from(bottom))].into_iter().skip(index) {
            (desk.rules.saved.x, desk.rules.saved.y) = (at.map(|_| x), at);
            desk.pass(1_000);
            let place = desk.place.unwrap();
            assert_eq!(place.y + place.height - place.height / 29 * 4, bottom - free, "{place:?}");
        }
    }
}

#[test]
fn only_the_edge_around_the_ball_lets_the_mouse_through() {
    let mut desk = Desk::new();
    let Place { x, y, width, .. } = desk.place.unwrap();
    let at = |x: i32, y: i32| Point { x: f64::from(x), y: f64::from(y) };
    let on = |desk: &Desk, x: i32, y: i32| desk.rules.on_edge(at(x, y), &desk.seen.screens);
    let middle = (x + width / 2, y + width / 2);
    for (a, b) in [(x, y), (x + 11, middle.1), (middle.0, y + width - 1), (x + width - 12, middle.1), (x + width - 1, y)] {
        assert!(on(&desk, a, b), "{a} {b}");
    }
    for (a, b) in [middle, (x + 12, y + 12), (x + width - 13, y + width - 13), (x - 1, y), (x + width, middle.1), (middle.0, y + width)] {
        assert!(!on(&desk, a, b), "{a} {b}");
    }
    // Not while it is held, and not while it is elsewhere.
    desk.seen.held = true;
    desk.rules.grab(at(middle.0, middle.1));
    assert!(!on(&desk, x, y));
    let desk = Desk::playing();
    assert!(!on(&desk, x, y));
}

// -- Another program has the whole screen ------------------------------------------------------------------------------

#[test]
fn it_goes_while_a_program_has_its_whole_screen() {
    let mut desk = Desk::new();
    desk.seen.full = Some(main_screen().full);
    desk.front(Some(OTHER));
    desk.pass(290);
    assert!(desk.at_desk());
    desk.pass(20);
    assert!(desk.rules.phase() == Phase::Idle && !desk.at_desk() && !desk.rules.resting());
    // Nobody is in front for a moment, which says nothing. And so does a look at something else.
    desk.seen.full = None;
    desk.front(None);
    desk.pass(5_000);
    desk.front(Some(OTHER));
    desk.pass(200);
    desk.seen.full = Some(main_screen().full);
    desk.pass(5_000);
    assert!(!desk.at_desk());
    desk.seen.full = None;
    desk.step();
    desk.pass(290);
    assert!(!desk.at_desk());
    desk.pass(20);
    assert!(desk.rules.resting() && desk.motions.is_empty() && desk.saves == 0);

    // On the other screen it is in nobody's way.
    desk.seen.full = Some(side_screen().full);
    desk.pass(5_000);
    assert!(desk.at_desk());
    (desk.rules.saved.x, desk.rules.saved.y) = (Some(3000.0), Some(1000.0));
    desk.pass(1_000);
    assert!(!desk.at_desk());
    desk.seen.full = Some(main_screen().full);
    desk.pass(2_000);
    assert!(desk.at_desk());
}

#[test]
fn a_game_that_starts_may_have_the_whole_screen() {
    let mut desk = loading(true);
    desk.seen.full = Some(main_screen().full);
    desk.pass(10_000);
    assert!(desk.rules.phase() == Phase::Starting && desk.at_desk());

    // Without a plugin the ball is only out while another window is in front.
    let mut desk = loading(false);
    desk.seen.front_is_game = false;
    desk.front(Some(OTHER));
    desk.pass(1_000);
    assert!(desk.rules.phase() == Phase::Unlinked && desk.at_desk());
    desk.seen.full = Some(main_screen().full);
    desk.pass(1_000);
    assert!(!desk.at_desk());
}

#[test]
fn out_of_the_game_it_only_shows_over_a_full_screen_when_something_waits() {
    let mut desk = Desk::playing();
    desk.seen.full = Some(main_screen().full);
    desk.pass(1_000);
    desk.front(Some(OTHER));
    desk.pass(3_000);
    assert!(desk.rules.phase() == Phase::Away && !desk.at_desk() && desk.motions.is_empty());
    assert_eq!(desk.shown("a"), [false]);
    desk.hear("a", GAME, BallState { shown: false, turn: true, ..state() });
    assert!(desk.rules.resting() && desk.rules.view("x").turn);
    desk.hear("a", GAME, BallState { shown: false, ..state() });
    assert!(!desk.at_desk());
    desk.front(Some(GAME));
    desk.pass(1_000);
    assert!(!desk.at_desk() && desk.motions.is_empty() && desk.shown("a") == [false, true]);

    // From a game that fills the screen to an ordinary window it jumps out as always, and when that game closes as well.
    desk.seen.full = None;
    desk.front(Some(OTHER));
    desk.pass(1_000);
    assert!(desk.motions.iter().any(|one| one.moving));
    let mut closes = Desk::playing();
    closes.seen.full = Some(main_screen().full);
    closes.pass(2_000);
    closes.rules.lose("a", closes.seen.now);
    (closes.seen.lost_alive, closes.seen.running) = (Some(false), Some(false));
    closes.step();
    assert!(closes.rules.phase() == Phase::Idle && closes.near(IN_GAME, 2.0));

    // Put away by the player it stays away, and where it belongs to the game it stays there.
    desk.seen.full = Some(main_screen().full);
    desk.hear("a", GAME, BallState { shown: false, hidden: true, turn: true, ..state() });
    desk.pass(1_000);
    assert!(!desk.at_desk());
    let mut desk = Desk::playing();
    desk.rules.settings(None, Some(Leave::Game));
    desk.seen.full = Some(main_screen().full);
    desk.front(Some(OTHER));
    desk.pass(3_000);
    assert!(!desk.at_desk() && desk.said.is_empty());
}

// -- Dragging --------------------------------------------------------------------------------------------------------

#[test]
fn a_click_is_a_tap_and_a_drag_is_saved() {
    let mut desk = Desk::new();
    let rest = desk.middle();
    desk.seen.cursor = rest;
    desk.seen.held = true;
    assert!(desk.rules.grab(rest) && !desk.rules.grab(rest));
    desk.pass(50);
    desk.seen.cursor.x += 5.0;
    desk.pass(50);
    desk.seen.held = false;
    desk.pass(10);
    assert_eq!((desk.taps, desk.saves, desk.middle()), (1, 0, rest));
    assert!(desk.motions.is_empty());

    desk.seen.held = true;
    desk.rules.grab(desk.seen.cursor);
    desk.seen.cursor.x -= 400.0;
    assert!(desk.step().lifted);
    desk.pass(50);
    desk.seen.cursor.y -= 300.0;
    assert!(!desk.step().lifted);
    desk.pass(50);
    assert!(desk.near(Point { x: rest.x - 400.0, y: rest.y - 300.0 }, 1.0));
    desk.seen.held = false;
    desk.pass(50);
    assert_eq!((desk.taps, desk.saves), (1, 1));
    assert!((desk.rules.saved.x.unwrap() - (rest.x - 400.0)).abs() < 1.0);
    let (first, last) = (desk.motions[0], desk.motions[desk.motions.len() - 1]);
    assert!(first.moving && !last.moving && last.vx == 0.0);
    assert!(desk.motions.len() < 8, "{:?}", desk.motions);

    // The same place after a restart.
    let at = desk.place;
    assert_eq!(Desk::with(desk.rules.saved.clone()).place, at);
}

#[test]
fn it_cannot_be_dropped_out_of_sight() {
    let mut desk = Desk::new();
    desk.seen.cursor = desk.middle();
    desk.seen.held = true;
    desk.rules.grab(desk.seen.cursor);
    desk.seen.cursor = Point { x: 400.0, y: 1079.0 };
    desk.pass(20);
    desk.seen.held = false;
    desk.pass(20);
    assert_eq!(desk.place.unwrap().y + 87 - 12, 1040);
}

#[test]
fn on_a_screen_with_another_scale_it_is_as_large_to_the_eye() {
    let mut desk = Desk::new();
    desk.seen.cursor = desk.middle();
    desk.seen.held = true;
    desk.rules.grab(desk.seen.cursor);
    desk.seen.cursor = Point { x: 4000.0, y: 900.0 };
    desk.pass(20);
    let place = desk.place.unwrap();
    assert_eq!((place.width, place.height), (29 * 6, 29 * 6));
    assert!(desk.near(desk.seen.cursor, 1.0));
    let middle = desk.motions.last().unwrap().middle;
    assert!((0.54..0.55).contains(&middle), "{middle}");
}

#[test]
fn it_is_not_taken_away_while_it_is_held() {
    let mut desk = Desk::playing();
    desk.front(Some(OTHER));
    desk.pass(2_000);
    desk.seen.cursor = desk.middle();
    desk.seen.held = true;
    desk.rules.grab(desk.seen.cursor);
    desk.front(Some(GAME));
    desk.pass(1_000);
    assert!(desk.at_desk() && !matches!(desk.rules.ball, Ball::Fly { .. }));
    desk.seen.held = false;
    desk.pass(2_000);
    assert!(!desk.at_desk());
}

// -- Without a game, and while one starts ----------------------------------------------------------------------------

#[test]
fn a_start_goes_over_into_the_game() {
    let mut desk = Desk::new();
    desk.rules.report(true, false, true, desk.seen.now);
    desk.pass(3_000);
    assert!(desk.rules.phase() == Phase::Starting && desk.at_desk());
    desk.rules.report(false, false, true, desk.seen.now);
    desk.pass(2_000);
    desk.seen.running = Some(true);
    desk.front(Some(GAME));
    desk.seen.front_is_game = true;
    desk.pass(20_000);
    // Its window is in front for long before there is a ball in it.
    assert!(desk.rules.phase() == Phase::Starting && desk.at_desk());
    desk.link("a", GAME);
    desk.hear("a", GAME, BallState::default());
    desk.pass(20_000);
    assert!(desk.rules.phase() == Phase::Starting && desk.at_desk());
    assert!(desk.said.is_empty(), "there is no ball in there that could be put away");
    desk.hear("a", GAME, BallState { ready: false, shown: false, ..state() });
    desk.pass(1_000);
    assert!(desk.rules.phase() == Phase::Starting && desk.at_desk());
    assert_eq!(desk.shown("a"), [false]);

    desk.hear("a", GAME, BallState { shown: false, ..state() });
    assert!(desk.rules.phase() == Phase::Inside && desk.at_desk());
    desk.pass(2_000);
    assert!(!desk.at_desk());
    assert_eq!(desk.shown("a"), [false, true]);
}

/// The game was started by somebody else, and its window is in front.
fn started_elsewhere(plugin: bool) -> Desk {
    let mut desk = Desk::new();
    desk.rules.report(false, false, plugin, desk.seen.now);
    desk.pass(3_000);
    assert!(desk.rules.phase() == Phase::Idle && desk.at_desk());
    desk.seen.running = Some(true);
    desk.seen.front_is_game = true;
    desk.seen.full = Some(main_screen().full);
    desk.front(Some(GAME));
    desk
}

/// The ball in the game is there, and the one on the desktop is to jump in.
fn jumps_in(desk: &mut Desk) {
    let home = desk.middle();
    desk.motions.clear();
    desk.said.clear();
    desk.hear("a", GAME, BallState { shown: false, ..state() });
    assert!(desk.rules.phase() == Phase::Inside && desk.near(home, 30.0) && desk.shown("a") == [false]);
    desk.pass(300);
    assert!(desk.at_desk() && !desk.near(home, 100.0) && !desk.near(IN_GAME, 20.0), "it is on its way");
    desk.pass(3_000);
    assert!(!desk.at_desk() && desk.shown("a") == [false, true] && desk.motions.iter().any(|motion| motion.moving));
}

#[test]
fn a_game_started_elsewhere_gets_the_ball_with_a_jump_as_well() {
    let mut desk = started_elsewhere(true);
    desk.pass(20_000);
    assert!(desk.rules.phase() == Phase::Starting && desk.at_desk() && desk.motions.is_empty());
    desk.link("a", GAME);
    desk.hear("a", GAME, BallState::default());
    desk.pass(200_000);
    assert!(desk.at_desk() && desk.said.is_empty(), "it waits as long as there is no ball in there");
    jumps_in(&mut desk);
}

#[test]
fn a_game_nobody_chose_gets_it_with_a_jump_once_it_connects() {
    let mut desk = Desk::new();
    desk.seen.full = Some(main_screen().full);
    desk.front(Some(GAME));
    desk.pass(5_000);
    assert!(desk.rules.phase() == Phase::Idle && !desk.at_desk(), "so far it is any program with the whole screen");
    desk.link("a", GAME);
    desk.hear("a", GAME, BallState::default());
    desk.pass(1_000);
    assert!(desk.rules.phase() == Phase::Starting && desk.at_desk());
    jumps_in(&mut desk);
}

#[test]
fn a_game_from_before_is_not_a_start() {
    // The launcher was opened while the game ran.
    let mut desk = Desk::new();
    desk.rules = Rules::new(Saved::default());
    desk.rules.set_page(true);
    desk.rules.report(false, false, true, desk.seen.now);
    desk.seen.running = Some(true);
    desk.pass(3_000);
    assert_eq!(desk.rules.phase(), Phase::Unlinked);

    // Another one was chosen that runs already.
    let mut desk = Desk::new();
    desk.rules.report(false, false, true, desk.seen.now);
    desk.rules.other_game();
    desk.seen.running = Some(true);
    desk.pass(3_000);
    assert_eq!(desk.rules.phase(), Phase::Unlinked);

    // Without a plugin nothing will ever connect.
    let mut desk = started_elsewhere(false);
    desk.pass(1_000);
    assert!(desk.rules.phase() == Phase::Unlinked && !desk.at_desk());

    // An old one connects and says nothing.
    let mut desk = started_elsewhere(true);
    desk.link("a", GAME);
    desk.pass(9_000);
    assert!(desk.rules.phase() == Phase::Unlinked && !desk.at_desk());
    desk.seen.running = Some(true);
    desk.pass(9_000);
    assert_eq!(desk.rules.phase(), Phase::Unlinked);
}

#[test]
fn a_game_that_closes_and_comes_back_is_waited_for_again() {
    let mut desk = Desk::playing();
    desk.rules.report(false, false, true, desk.seen.now);
    desk.rules.lose("a", desk.seen.now);
    desk.seen.lost_alive = Some(false);
    desk.seen.running = Some(false);
    desk.front(Some(OTHER));
    desk.pass(20_000);
    assert!(desk.rules.phase() == Phase::Idle && desk.at_desk());
    desk.seen.running = Some(true);
    desk.step();
    assert_eq!(desk.rules.phase(), Phase::Starting);
}

// -- Its size --------------------------------------------------------------------------------------------------------

#[test]
fn on_the_desktop_it_has_a_size_of_its_own() {
    let mut desk = Desk::playing();
    desk.rules.resize(126.0);
    desk.step();
    assert_eq!(desk.rules.view("x").size, 126.0);
    desk.front(Some(OTHER));
    desk.pass(3_000);
    assert_eq!(desk.place.unwrap().width, SPAN * 6);
    desk.hear("a", GAME, BallState { size: 84.0, shown: false, ..state() });
    desk.pass(1_000);
    assert_eq!((desk.place.unwrap().width, desk.rules.saved.size), (SPAN * 6, 84.0), "the other one changes alone");
    let saves = desk.saves;
    desk.rules.resize(126.0);
    desk.step();
    assert_eq!(desk.saves, saves);
}

#[test]
fn with_another_size_it_stays_at_the_edge_it_touched() {
    let sit = |x: f64, y: f64| Saved { x: Some(x), y: Some(y), ..Saved::default() };
    let bottom = 1040.0;
    let mut desk = Desk::with(sit(900.0, 1_060.0));
    for size in [42.0, 189.0, 63.0] {
        desk.rules.resize(size);
        desk.step();
        let place = desk.place.unwrap();
        let part = (size / 21.0).round() as i32;
        assert_eq!(place.y + place.height - ROOM * part, bottom as i32, "{size}");
        assert!(desk.near(Point { x: 900.0, y: desk.middle().y }, 1.0));
    }
    // In the middle of the screen it grows to all sides.
    let mut desk = Desk::with(sit(900.0, 500.0));
    desk.rules.resize(189.0);
    desk.step();
    assert!(desk.near(Point { x: 900.0, y: 500.0 }, 1.0));
    // The game says that the ball is larger now, and nobody has chosen a size out here.
    let mut desk = Desk::with(sit(0.0, 1_060.0));
    desk.rules.saved.size = 126.0;
    desk.step();
    let place = desk.place.unwrap();
    assert_eq!((place.x + ROOM * 6, place.y + place.height - ROOM * 6), (0, bottom as i32));
}

#[test]
fn a_size_that_is_tried_out_does_not_move_it() {
    // Large, it has no room there and is pushed away from the edges. That is not where the player has put it.
    let at = Point { x: 1850.0, y: 960.0 };
    let mut desk = Desk::with(Saved { x: Some(at.x), y: Some(at.y), ..Saved::default() });
    for size in [84.0, 105.0, 126.0, 147.0, 168.0, 189.0, 168.0, 126.0, 84.0, 63.0] {
        desk.rules.resize(size);
        desk.step();
    }
    assert!(desk.near(at, 1.0), "{:?}", desk.place);

    // The screen it was on is not there for a while, and meanwhile it gets another size.
    let at = Point { x: 3000.0, y: 1000.0 };
    let mut desk = Desk::with(Saved { x: Some(at.x), y: Some(at.y), ..Saved::default() });
    desk.seen.screens.truncate(1);
    desk.step();
    desk.rules.resize(126.0);
    desk.step();
    assert!(!desk.near(at, 500.0));
    desk.seen.screens.push(side_screen());
    desk.pass(1_000);
    assert!(desk.near(at, 1.0), "{:?}", desk.place);
}

#[test]
fn a_game_without_its_ball_is_waited_for_whatever_else_is_heard() {
    // Another game has its ball, and closes while this one is still loading.
    let mut desk = Desk::playing();
    desk.link("b", OTHER);
    desk.hear("b", OTHER, BallState::default());
    desk.pass(1_000);
    assert_ne!(desk.rules.phase(), Phase::Starting);
    desk.rules.lose("a", desk.seen.now);
    desk.seen.lost_alive = Some(false);
    desk.pass(1_000);
    assert_eq!(desk.rules.phase(), Phase::Starting);

    // The main window finds that the game it knows of has no plugin. This one has.
    desk.rules.report(false, false, false, desk.seen.now);
    for _ in 0..20 {
        desk.step();
        assert_eq!(desk.rules.phase(), Phase::Starting);
    }
}

#[test]
fn on_its_way_it_grows_from_one_size_into_the_other() {
    // In the game a cell has 1920 * 0.05 / 21 pixels.
    let inside = SPAN * 5;
    let mut desk = Desk::playing();
    desk.rules.resize(189.0);
    desk.front(Some(OTHER));
    desk.pass(400);
    assert_eq!(desk.place.unwrap().width, inside, "it starts as the one in the game");
    let mut before = inside;
    for _ in 0..200 {
        desk.pass(10);
        let width = desk.place.unwrap().width;
        assert!(width == before || width == before + SPAN, "{before} {width}");
        before = width;
    }
    assert_eq!(before, SPAN * 9);
    desk.front(Some(GAME));
    desk.pass(5_000);
    assert!(!desk.at_desk());
}

#[test]
fn a_start_that_fails_or_never_shows_up_is_forgotten() {
    let mut desk = Desk::new();
    desk.rules.report(true, false, true, desk.seen.now);
    desk.pass(1_000);
    desk.rules.report(false, false, true, desk.seen.now);
    desk.rules.report(false, true, true, desk.seen.now);
    desk.step();
    assert_eq!(desk.rules.phase(), Phase::Idle);

    // Nothing is known of a failure, but no game comes up either. Before that a plugin is downloaded for a long time.
    desk.rules.report(true, false, true, desk.seen.now);
    desk.pass(400_000);
    assert_eq!(desk.rules.phase(), Phase::Starting);
    desk.rules.report(false, false, true, desk.seen.now);
    desk.pass(29_000);
    assert_eq!(desk.rules.phase(), Phase::Starting);
    desk.pass(3_000);
    assert_eq!(desk.rules.phase(), Phase::Idle);

    // The game came and went. Steam may start it once more, for which there is a little time.
    desk.rules.report(true, false, true, desk.seen.now);
    desk.rules.report(false, false, true, desk.seen.now);
    desk.seen.running = Some(true);
    desk.pass(3_000);
    desk.seen.running = Some(false);
    desk.pass(3_000);
    desk.seen.running = Some(true);
    desk.pass(3_000);
    desk.seen.running = Some(false);
    desk.pass(4_000);
    assert_eq!(desk.rules.phase(), Phase::Starting);
    desk.pass(3_000);
    assert_eq!(desk.rules.phase(), Phase::Idle);
    assert!(desk.at_desk());
}

#[test]
fn a_plugin_that_never_connects_is_given_up_after_three_minutes() {
    let mut desk = Desk::new();
    desk.rules.report(true, false, true, desk.seen.now);
    desk.rules.report(false, false, true, desk.seen.now);
    desk.seen.running = Some(true);
    desk.seen.front_is_game = true;
    desk.front(Some(GAME));
    desk.pass(179_000);
    assert!(desk.rules.phase() == Phase::Starting && desk.at_desk());
    desk.pass(2_000);
    // It may have a ball of its own in there.
    assert!(desk.rules.phase() == Phase::Unlinked && !desk.at_desk());
    desk.seen.front_is_game = false;
    desk.front(Some(OTHER));
    desk.pass(1_000);
    assert!(desk.rules.phase() == Phase::Unlinked && desk.at_desk());
}

/// A game that was started and is in front, without being connected yet.
fn loading(plugin: bool) -> Desk {
    let mut desk = Desk::new();
    desk.rules.report(true, false, plugin, desk.seen.now);
    desk.pass(1_000);
    desk.rules.report(false, false, plugin, desk.seen.now);
    desk.pass(1_000);
    desk.seen.running = Some(true);
    desk.seen.front_is_game = true;
    desk.front(Some(GAME));
    desk
}

#[test]
fn an_old_plugin_has_a_ball_of_its_own_and_is_not_waited_for() {
    let mut desk = loading(true);
    desk.pass(20_000);
    desk.link("a", GAME);
    desk.pass(7_900);
    assert!(desk.rules.phase() == Phase::Starting && desk.at_desk());
    desk.pass(200);
    assert!(desk.rules.phase() == Phase::Unlinked && !desk.at_desk() && desk.said.is_empty());
    desk.seen.front_is_game = false;
    desk.front(Some(OTHER));
    desk.pass(1_000);
    assert!(desk.rules.phase() == Phase::Unlinked && desk.at_desk());

    // It was only very slow.
    desk.front(Some(GAME));
    desk.pass(1_000);
    desk.hear("a", GAME, state());
    desk.pass(1_000);
    assert!(desk.rules.phase() == Phase::Inside && !desk.at_desk() && desk.shown("a") == [true]);
}

#[test]
fn an_old_plugin_from_before_says_nothing_about_a_new_game() {
    let mut desk = Desk::new();
    desk.link("old", SECOND);
    desk.pass(60_000);
    assert_eq!(desk.rules.phase(), Phase::Unlinked);
    desk.rules.report(true, false, true, desk.seen.now);
    desk.rules.report(false, false, true, desk.seen.now);
    desk.seen.front_is_game = true;
    desk.front(Some(GAME));
    desk.pass(20_000);
    assert!(desk.rules.phase() == Phase::Starting && desk.at_desk());
    desk.link("a", GAME);
    desk.hear("a", GAME, state());
    assert_eq!(desk.rules.phase(), Phase::Inside);
}

#[test]
fn without_a_plugin_nobody_is_waited_for() {
    let mut desk = loading(false);
    assert!(desk.rules.phase() == Phase::Unlinked);
    desk.pass(1_000);
    assert!(!desk.at_desk());

    // While the launcher is at work the plugin may still be on its way, and what it says last counts.
    let mut desk = Desk::new();
    desk.rules.report(true, false, false, desk.seen.now);
    desk.pass(60_000);
    assert!(desk.rules.phase() == Phase::Starting && desk.at_desk());
    desk.rules.report(true, false, true, desk.seen.now);
    desk.pass(1_000);
    desk.rules.report(false, false, true, desk.seen.now);
    desk.seen.running = Some(true);
    desk.pass(60_000);
    assert_eq!(desk.rules.phase(), Phase::Starting);

    // No game is there yet, so it is still a start.
    let mut desk = Desk::new();
    desk.rules.report(true, false, true, desk.seen.now);
    desk.rules.report(false, false, false, desk.seen.now);
    desk.pass(5_000);
    assert_eq!(desk.rules.phase(), Phase::Starting);
    desk.seen.running = Some(true);
    desk.pass(1_000);
    assert_eq!(desk.rules.phase(), Phase::Unlinked);
}

#[test]
fn a_plugin_without_a_ball_only_says_that_it_is_there() {
    let known = Saved { look: "tv".into(), figure: 105, size: 84.0, alpha: 0.5, quick: quick(false).unwrap(), ..Saved::default() };
    let mut desk = Desk::with(known.clone());
    desk.rules.flip("cards", true, desk.seen.now);
    desk.step();
    desk.saves = 0;
    desk.link("a", GAME);
    desk.hear("a", GAME, BallState::default());
    desk.pass(10_000);
    assert!(desk.said.is_empty() && desk.saves == 0 && desk.rules.linked().is_none());
    let saved = &desk.rules.saved;
    assert_eq!((&saved.look, saved.figure, saved.size, saved.alpha, &saved.quick), (&known.look, 105, 84.0, 0.5, &known.quick));
    assert!(desk.rules.view("x").pending_switches);

    desk.hear("a", GAME, BallState { look: "tv".into(), figure: 105, quick: quick(false), ..state() });
    assert_eq!(desk.said.iter().filter(|(_, _, command)| !command.switches.is_empty()).count(), 1);
}

#[test]
fn a_game_that_is_not_connected_keeps_its_own_ball() {
    let mut desk = Desk::new();
    desk.seen.running = Some(true);
    desk.step();
    assert!(desk.rules.phase() == Phase::Unlinked && desk.at_desk());
    desk.seen.front_is_game = true;
    desk.front(Some(GAME));
    desk.pass(1_000);
    assert!(!desk.at_desk());
    desk.seen.front_is_game = false;
    desk.front(Some(OTHER));
    desk.pass(1_000);
    assert!(desk.at_desk() && desk.motions.is_empty(), "nobody knows where its ball is");
    desk.seen.running = Some(false);
    desk.pass(1_000);
    assert_eq!(desk.rules.phase(), Phase::Idle);
}

// -- Out of the game and back ----------------------------------------------------------------------------------------

#[test]
fn leaving_the_game_it_jumps_out_and_the_games_ball_goes() {
    let mut desk = Desk::playing();
    desk.front(Some(OTHER));
    desk.pass(290);
    assert!(!desk.at_desk() && desk.said.is_empty());
    desk.pass(20);
    // First it is drawn exactly over the one in the game, and only then the other one goes.
    assert!(desk.rules.phase() == Phase::Away && desk.near(IN_GAME, 1.0), "{:?}", desk.place);
    assert!(desk.said.is_empty() && desk.motions.is_empty());
    desk.pass(PAINT_MS);
    assert_eq!(desk.shown("a"), [false]);
    desk.pass(200);
    assert!(matches!(desk.rules.ball, Ball::Fly { .. }) && desk.motions.iter().any(|one| one.moving));
    assert!(!desk.near(IN_GAME, 20.0) && !desk.rules.resting());
    desk.pass(900);
    assert_eq!(desk.place, Desk::new().place);
    assert!(desk.rules.resting() && !desk.motions.last().unwrap().moving);
    assert_eq!(desk.saves, 0);
}

#[test]
fn coming_back_it_jumps_in_and_waits_for_the_games_ball() {
    let mut desk = Desk::playing();
    desk.front(Some(OTHER));
    desk.pass(3_000);
    desk.hear("a", GAME, BallState { shown: false, ..state() });
    desk.said.clear();

    desk.front(Some(GAME));
    desk.pass(110);
    assert!(desk.rules.resting());
    desk.pass(20);
    assert!(desk.rules.phase() == Phase::Inside && !desk.rules.resting() && desk.at_desk());
    desk.pass(500);
    assert!(desk.said.is_empty(), "both would be seen: {:?}", desk.said);
    while desk.said.is_empty() {
        desk.pass(8);
    }
    assert_eq!(desk.shown("a"), [true]);
    assert!(desk.near(IN_GAME, 1.0));
    desk.pass(50);
    assert!(desk.at_desk(), "without an answer there would be none at all");
    // An answer to something else does not count.
    desk.hear("a", GAME, BallState { shown: false, turn: true, ..state() });
    assert!(desk.at_desk());
    desk.hear("a", GAME, state());
    desk.pass(40);
    assert!(desk.at_desk(), "it has not drawn it yet");
    desk.hear("a", GAME, BallState { turn: true, ..state() });
    desk.pass(20);
    assert!(!desk.at_desk());
}

#[test]
fn an_answer_at_the_last_moment_does_not_take_any_longer() {
    let mut desk = Desk::playing();
    desk.front(Some(OTHER));
    desk.pass(3_000);
    desk.said.clear();
    desk.front(Some(GAME));
    while desk.said.is_empty() {
        desk.pass(8);
    }
    desk.pass(385);
    desk.hear("a", GAME, state());
    assert!(desk.at_desk());
    desk.pass(20);
    assert!(!desk.at_desk());
}

#[test]
fn a_ball_that_the_game_has_taken_back_is_not_flown_to() {
    let away = BallState { shown: false, ..state() };
    let mut desk = Desk::playing();
    desk.front(Some(OTHER));
    desk.pass(3_000);
    desk.hear("a", GAME, away.clone());
    desk.front(Some(GAME));
    desk.pass(400);
    assert!(matches!(desk.rules.ball, Ball::Fly { to: Some(_), .. }));
    desk.hear("a", GAME, BallState { turn: true, ..away.clone() });
    desk.pass(50);
    assert!(desk.at_desk());
    desk.hear("a", GAME, state());
    assert!(desk.rules.ball == Ball::In("a".into()) && !desk.at_desk());
    desk.pass(2_000);
    assert_eq!(desk.shown("a"), [false, true]);
    assert!(!desk.motions.last().unwrap().moving);

    // The player was even faster than the jump.
    desk.hear("a", GAME, state());
    desk.front(Some(OTHER));
    desk.pass(600);
    desk.hear("a", GAME, away);
    desk.pass(1_400);
    desk.front(Some(GAME));
    desk.pass(100);
    desk.hear("a", GAME, state());
    desk.pass(30);
    assert!(desk.rules.phase() == Phase::Inside && !desk.at_desk());

    // Right after the start the game may still say what was so before it was told.
    let mut desk = loading(true);
    desk.pass(1_000);
    desk.link("a", GAME);
    desk.hear("a", GAME, state());
    desk.pass(50);
    desk.hear("a", GAME, BallState { quick: quick(true), ..state() });
    desk.pass(50);
    assert!(matches!(desk.rules.ball, Ball::Fly { to: Some(_), .. }));
}

/// A game that believes to be in front shows its ball after three seconds, whatever it was told.
struct Stubborn {
    told: usize,
    away: Option<u64>,
}

impl Stubborn {
    fn live(&mut self, desk: &mut Desk, ms: u64) {
        let end = desk.seen.now + ms;
        while desk.seen.now < end {
            desk.pass(50);
            let orders = desk.shown("a");
            if let Some(shown) = orders.get(self.told..).and_then(|new| new.last()) {
                self.told = orders.len();
                self.away = (!shown).then_some(desk.seen.now);
                desk.hear("a", GAME, BallState { shown: *shown, ..state() });
            }
            if self.away.is_some_and(|at| desk.seen.now >= at + 3_000) {
                self.away = None;
                desk.hear("a", GAME, state());
            }
        }
    }
}

#[test]
fn a_game_that_takes_its_ball_back_keeps_it_until_the_front_changes() {
    let mut desk = Desk::playing();
    let mut game = Stubborn { told: 0, away: None };
    desk.front(Some(OTHER));
    game.live(&mut desk, 3_000);
    assert!(desk.rules.resting() && desk.shown("a") == [false]);
    game.live(&mut desk, 1_000);
    assert!(desk.rules.phase() == Phase::Away && !desk.at_desk() && desk.shown("a") == [false, true]);
    // It does not go to and fro.
    desk.motions.clear();
    game.live(&mut desk, 60_000);
    desk.front(None);
    game.live(&mut desk, 1_000);
    desk.front(Some(HUB));
    game.live(&mut desk, 5_000);
    assert!(!desk.at_desk() && desk.shown("a") == [false, true] && desk.motions.is_empty());

    // The player comes back and leaves: now it is as always.
    desk.front(Some(GAME));
    game.live(&mut desk, 2_000);
    assert!(desk.rules.phase() == Phase::Inside && !desk.at_desk() && desk.shown("a") == [false, true]);
    desk.front(Some(OTHER));
    game.live(&mut desk, 2_500);
    assert!(desk.rules.resting() && desk.shown("a") == [false, true, false]);
    desk.hear("a", GAME, BallState { shown: false, turn: true, ..state() });
    desk.pass(5_000);
    assert!(desk.rules.resting(), "a game that only tells something else has not taken it");
}

#[test]
fn a_game_that_is_slow_to_put_its_ball_away_has_not_taken_it_back() {
    let mut desk = Desk::playing();
    desk.front(Some(OTHER));
    desk.pass(500);
    assert_eq!(desk.shown("a"), [false]);
    desk.hear("a", GAME, BallState { turn: true, ..state() });
    desk.pass(100);
    desk.hear("a", GAME, BallState { shown: false, ..state() });
    desk.pass(3_000);
    assert!(desk.rules.resting() && desk.shown("a") == [false]);
}

#[test]
fn a_game_that_does_not_answer_is_waited_for_only_a_moment() {
    let mut desk = Desk::playing();
    desk.front(Some(OTHER));
    desk.pass(3_000);
    desk.said.clear();
    desk.front(Some(GAME));
    while desk.said.is_empty() {
        desk.pass(8);
    }
    desk.pass(390);
    assert!(desk.at_desk());
    desk.pass(20);
    assert!(!desk.at_desk());
}

#[test]
fn a_quick_look_elsewhere_changes_nothing() {
    let mut desk = Desk::playing();
    for _ in 0..20 {
        desk.front(Some(OTHER));
        desk.pass(250);
        desk.front(Some(GAME));
        desk.pass(100);
    }
    assert!(!desk.at_desk() && desk.said.is_empty() && desk.motions.is_empty());

    desk.front(Some(OTHER));
    desk.pass(3_000);
    desk.said.clear();
    for _ in 0..20 {
        desk.front(Some(GAME));
        desk.pass(100);
        desk.front(Some(OTHER));
        desk.pass(100);
    }
    assert!(desk.rules.resting() && desk.said.is_empty());
}

#[test]
fn while_windows_changes_the_window_nothing_is_decided() {
    let mut desk = Desk::playing();
    desk.front(None);
    desk.pass(5_000);
    assert!(desk.rules.phase() == Phase::Inside && !desk.at_desk());
    desk.front(Some(OTHER));
    desk.pass(3_000);
    desk.front(None);
    desk.pass(5_000);
    assert!(desk.rules.phase() == Phase::Away && desk.rules.resting());
}

#[test]
fn a_locked_screen_keeps_nobody_awake() {
    let mut desk = Desk::playing();
    desk.seen.full = Some(main_screen().full);
    desk.front(Some(OTHER));
    desk.pass(200);
    assert!(desk.rules.wait(desk.seen.now) < TICK);
    desk.front(None);
    desk.pass(5_000);
    assert!(desk.rules.phase() == Phase::Inside && desk.rules.wait(desk.seen.now) == TICK);
    desk.front(Some(GAME));
    desk.pass(1_000);
    assert!(!desk.at_desk() && desk.said.is_empty());
}

#[test]
fn halfway_it_turns_around_where_it_is() {
    let mut desk = Desk::playing();
    desk.front(Some(OTHER));
    desk.pass(700);
    assert!(matches!(desk.rules.ball, Ball::Fly { to: None, .. }));
    desk.front(Some(GAME));
    let mut before = desk.middle();
    for _ in 0..400 {
        desk.pass(4);
        if !desk.at_desk() {
            break;
        }
        assert!(desk.near(before, 40.0), "it leapt from {before:?} to {:?}", desk.middle());
        before = desk.middle();
    }
    assert!(!desk.at_desk() && desk.near_last(before, IN_GAME));
    assert_eq!(desk.shown("a"), [false, true]);

    // And the other way around.
    desk.hear("a", GAME, state());
    desk.front(Some(OTHER));
    desk.pass(3_000);
    desk.front(Some(GAME));
    desk.pass(400);
    assert!(matches!(desk.rules.ball, Ball::Fly { to: Some(_), .. }));
    desk.said.clear();
    desk.front(Some(OTHER));
    desk.pass(3_000);
    assert!(desk.rules.resting() && desk.said.is_empty());
}

impl Desk {
    fn near_last(&self, last: Point, at: Point) -> bool {
        (last.x - at.x).hypot(last.y - at.y) <= 2.0
    }
}

#[test]
fn without_animations_it_is_simply_there() {
    let mut desk = Desk::playing();
    desk.seen.still = true;
    desk.front(Some(OTHER));
    desk.pass(310);
    assert!(desk.rules.resting() && desk.shown("a") == [false]);
    desk.front(Some(GAME));
    desk.pass(130);
    assert_eq!(desk.shown("a"), [false, true]);
    desk.hear("a", GAME, state());
    desk.pass(60);
    assert!(!desk.at_desk() && desk.motions.is_empty());
}

#[test]
fn from_a_minimised_game_it_still_jumps_out_where_it_was() {
    let mut desk = Desk::playing();
    desk.seen.clients.clear();
    desk.front(Some(OTHER));
    desk.pass(310);
    assert!(desk.near(IN_GAME, 1.0));
    desk.pass(3_000);
    desk.front(Some(GAME));
    desk.seen.clients.push((GAME, Area { left: 0, top: 0, right: 960, bottom: 540 }));
    desk.pass(3_000);
    assert!(!desk.at_desk());
}

#[test]
fn a_ball_whose_place_is_unknown_does_not_jump() {
    let mut desk = Desk::playing();
    desk.hear("a", GAME, BallState { w: 0.0, h: 0.0, x: 7.0, ..state() });
    desk.front(Some(OTHER));
    desk.pass(310);
    assert!(desk.rules.resting() && desk.shown("a") == [false]);
    desk.front(Some(GAME));
    desk.pass(130);
    assert!(desk.motions.is_empty() && desk.shown("a") == [false, true]);
}

// -- What the player has set -----------------------------------------------------------------------------------------

#[test]
fn a_ball_put_away_in_the_game_is_not_brought_out() {
    let mut desk = Desk::playing();
    desk.hear("a", GAME, BallState { shown: false, hidden: true, ..state() });
    desk.front(Some(OTHER));
    desk.pass(3_000);
    assert!(desk.rules.phase() == Phase::Away && !desk.at_desk() && desk.motions.is_empty());
    // It may be seen again, and the game tells.
    desk.hear("a", GAME, BallState { shown: false, ..state() });
    desk.pass(1_000);
    assert!(desk.at_desk());

    desk.hear("a", GAME, BallState { shown: false, hidden: true, ..state() });
    assert!(!desk.at_desk());
    desk.seen.lost_alive = Some(false);
    desk.seen.running = Some(false);
    desk.rules.lose("a", desk.seen.now);
    desk.step();
    assert!(desk.rules.phase() == Phase::Idle && desk.rules.resting(), "without a game it is a button of the launcher");
}

#[test]
fn it_can_stay_in_the_game() {
    let mut desk = Desk::playing();
    desk.rules.settings(None, Some(Leave::Game));
    desk.pass(100);
    desk.front(Some(OTHER));
    desk.pass(3_000);
    assert!(desk.rules.phase() == Phase::Away && !desk.at_desk() && desk.said.is_empty());
    assert_eq!(desk.saves, 1);
    desk.front(Some(GAME));
    desk.pass(3_000);
    assert!(!desk.at_desk() && desk.said.is_empty());

    // Changed while the player is elsewhere, it comes out and goes back at once.
    desk.front(Some(OTHER));
    desk.pass(1_500);
    desk.rules.settings(None, Some(Leave::Desk));
    desk.pass(100);
    assert!(desk.rules.resting() && desk.shown("a") == [false]);
    desk.rules.settings(None, Some(Leave::Game));
    desk.pass(600);
    assert!(!desk.at_desk() && desk.shown("a") == [false, true]);
    desk.seen.lost_alive = Some(false);
    desk.seen.running = Some(false);
    desk.rules.lose("a", desk.seen.now);
    desk.pass(1_000);
    assert!(desk.at_desk());
}

#[test]
fn a_ball_that_is_not_wanted_leaves_the_game_its_own() {
    let mut desk = Desk::playing();
    desk.front(Some(OTHER));
    desk.pass(3_000);
    desk.rules.settings(Some(false), None);
    desk.step();
    assert!(!desk.at_desk() && desk.shown("a") == [false, true] && desk.saves == 1);
    desk.front(Some(GAME));
    desk.pass(1_000);
    desk.front(Some(OTHER));
    desk.pass(3_000);
    assert!(!desk.at_desk() && desk.shown("a") == [false, true]);
    desk.rules.settings(Some(false), None);
    desk.step();
    assert_eq!(desk.saves, 1);
    desk.rules.settings(Some(true), None);
    desk.step();
    assert!(desk.at_desk());
    let saved = Saved { shown: false, ..Saved::default() };
    assert!(!Desk::with(saved).at_desk());
}

#[test]
fn a_page_that_is_gone_leaves_no_game_without_a_ball() {
    let mut desk = Desk::playing();
    desk.front(Some(OTHER));
    desk.pass(3_000);
    assert_eq!(desk.shown("a"), [false]);
    desk.rules.set_page(false);
    desk.step();
    assert!(!desk.at_desk() && desk.shown("a") == [false, true]);
}

// -- The end of a game -----------------------------------------------------------------------------------------------

#[test]
fn when_the_game_closes_the_ball_falls_out() {
    let mut desk = Desk::playing();
    desk.rules.lose("a", desk.seen.now);
    desk.seen.lost_alive = Some(false);
    desk.seen.running = Some(false);
    desk.step();
    assert!(desk.rules.phase() == Phase::Idle && desk.near(IN_GAME, 2.0));
    desk.pass(2_000);
    assert!(desk.rules.resting() && desk.said.is_empty());
}

#[test]
fn a_connection_that_ends_while_the_game_runs_leaves_its_ball_in_there() {
    let mut desk = Desk::playing();
    desk.rules.lose("a", desk.seen.now);
    desk.seen.lost_alive = Some(true);
    desk.pass(2_000);
    assert!(desk.rules.phase() == Phase::Unlinked && !desk.at_desk());
    desk.front(Some(OTHER));
    desk.pass(1_000);
    assert!(desk.rules.phase() == Phase::Unlinked && desk.rules.resting());
    // It connects again.
    desk.front(Some(GAME));
    desk.pass(1_000);
    assert!(!desk.at_desk());
    desk.rules.link("b", GAME, desk.seen.now);
    desk.step();
    desk.hear("b", GAME, state());
    desk.pass(1_000);
    assert!(desk.rules.phase() == Phase::Inside && !desk.at_desk() && desk.shown("b") == [true]);
    assert_eq!(desk.rules.lost_pid(), None);
    // Nobody knows of it, or for the second time.
    desk.rules.lose("a", desk.seen.now);
    desk.step();
    assert_eq!(desk.rules.phase(), Phase::Inside);
}

#[test]
fn a_game_that_closes_while_the_ball_is_on_its_way_brings_it_home() {
    let mut desk = Desk::playing();
    desk.front(Some(OTHER));
    desk.pass(3_000);
    desk.front(Some(GAME));
    desk.pass(500);
    assert!(matches!(desk.rules.ball, Ball::Fly { to: Some(_), .. }));
    desk.rules.lose("a", desk.seen.now);
    desk.seen.lost_alive = Some(false);
    desk.seen.running = Some(false);
    desk.pass(2_000);
    assert!(desk.rules.phase() == Phase::Idle && desk.rules.resting());
}

#[test]
fn a_new_connection_of_the_same_game_may_come_before_the_old_one_ends() {
    let mut desk = Desk::playing();
    desk.rules.link("b", GAME, desk.seen.now);
    desk.hear("b", GAME, state());
    desk.rules.lose("a", desk.seen.now);
    desk.pass(1_000);
    assert!(desk.rules.phase() == Phase::Inside && !desk.at_desk() && desk.rules.lost_pid().is_none());
    desk.front(Some(OTHER));
    desk.pass(3_000);
    assert!(desk.rules.resting() && desk.shown("b").last() == Some(&false));
}

// -- Several games ---------------------------------------------------------------------------------------------------

fn two_games() -> Desk {
    let mut desk = Desk::playing();
    desk.link("b", SECOND);
    desk.hear("b", SECOND, BallState { look: "tv".into(), turn: true, speed: "2".into(), ..state() });
    desk.pass(500);
    desk
}

#[test]
fn with_two_games_the_ball_is_in_the_one_in_front() {
    let mut desk = two_games();
    assert_eq!((desk.shown("a"), desk.shown("b")), (vec![], vec![false]));
    assert_eq!(desk.rules.view("x").look, "ufo", "the one in front counts");

    desk.front(Some(SECOND));
    desk.pass(1_000);
    assert!(desk.rules.phase() == Phase::Inside && !desk.at_desk() && desk.motions.is_empty());
    assert_eq!((desk.shown("a"), desk.shown("b")), (vec![false], vec![false, true]));
    assert_eq!(desk.rules.view("x").look, "tv");

    desk.front(Some(OTHER));
    desk.pass(3_000);
    assert!(desk.rules.resting() && desk.shown("b") == [false, true, false]);
    let view = desk.rules.view("x");
    assert!(view.turn && view.speed == "2" && desk.rules.back_to() == Some(SECOND));
    desk.front(Some(GAME));
    desk.pass(3_000);
    assert!(!desk.at_desk() && desk.shown("a") == [false, true] && desk.shown("b") == [false, true, false]);
    assert!(!desk.rules.view("x").turn, "in the game its own ball tells");

    desk.seen.matches = vec![("a".into(), true)];
    desk.step();
    assert!(desk.rules.view("x").in_match);
}

#[test]
fn with_two_games_one_may_close() {
    let mut desk = two_games();
    desk.front(Some(SECOND));
    desk.pass(1_000);
    desk.rules.lose("b", desk.seen.now);
    desk.seen.lost_alive = Some(false);
    desk.front(Some(OTHER));
    desk.pass(3_000);
    assert!(desk.rules.phase() == Phase::Away && desk.rules.resting());
    assert_eq!(desk.rules.linked(), Some("a"));
}

#[test]
fn a_second_game_that_is_still_loading_gets_no_second_ball() {
    let mut desk = Desk::playing();
    desk.front(Some(OTHER));
    desk.pass(3_000);
    // Started without a plugin, or with an old one: what it draws is not known.
    desk.seen.front_is_game = true;
    desk.front(Some(SECOND));
    desk.pass(1_000);
    assert!(desk.rules.phase() == Phase::Away && !desk.at_desk());
    desk.seen.front_is_game = false;
    desk.front(Some(OTHER));
    desk.pass(1_000);
    assert!(desk.at_desk());
}

// -- Look, figure and switches ---------------------------------------------------------------------------------------

fn quick(on: bool) -> Option<Vec<Quick>> {
    Some(vec![Quick { id: "cards".into(), name: "卡牌".into(), on }])
}

#[test]
fn what_the_game_says_is_remembered() {
    let mut desk = Desk::playing();
    let cells = "0".repeat(16 * 16 * 6);
    desk.hear("a", GAME, BallState {
        look: "tv".into(), figure: 105, size: 84.0, alpha: 0.5, quick: quick(true),
        cells: Some(Figure { id: 105, cells: cells.clone() }), ..state()
    });
    assert_eq!(desk.rules.view("x").cells, Some(Cells { id: 105, cells }));
    let saved = &desk.rules.saved;
    assert_eq!((saved.look.as_str(), saved.figure, saved.size, saved.alpha), ("tv", 105, 84.0, 0.5));
    assert_eq!(saved.quick, quick(true).unwrap());
    assert_eq!(desk.saves, 1);
    // The same once more is nothing new, and a list that is not there yet takes nothing away.
    desk.hear("a", GAME, BallState { look: "tv".into(), figure: 105, size: 84.0, alpha: 0.5, turn: true, ..state() });
    assert!(desk.saves == 1 && desk.rules.saved.quick.len() == 1);
    desk.hear("a", GAME, BallState { look: "No Look!".into(), figure: 105, size: f64::NAN, alpha: 0.5, ..state() });
    assert!(desk.rules.saved.look == "tv" && desk.rules.saved.size.is_finite());
}

#[test]
fn without_a_game_a_switch_waits_for_the_next_one() {
    let saved = Saved { quick: quick(false).unwrap(), ..Saved::default() };
    let mut desk = Desk::with(saved);
    desk.rules.flip("cards", true, desk.seen.now);
    desk.rules.flip("unknown", true, desk.seen.now);
    desk.rules.look("tv", desk.seen.now);
    desk.rules.look("no such look", desk.seen.now);
    desk.rules.figure(105, desk.seen.now);
    desk.rules.figure(-3, desk.seen.now);
    desk.step();
    let view = desk.rules.view("x");
    assert!(view.quick[0].on && view.pending_switches && view.look == "tv" && view.figure == 105);
    assert!(desk.said.is_empty() && desk.saves == 1);

    // It is still there after a restart, and the game gets it once, with its first state.
    let mut desk = Desk::with(desk.rules.for_disk());
    desk.link("a", GAME);
    assert!(desk.said.is_empty());
    desk.hear("a", GAME, BallState { ready: false, quick: quick(false), ..state() });
    let wanted = Command { shown: Some(false), look: Some("tv".into()), figure: Some(105), switches: [("cards".to_owned(), true)].into() };
    assert_eq!(desk.said.iter().map(|(_, id, command)| (id.as_str(), command)).collect::<Vec<_>>(), [("a", &wanted)]);
    assert!(desk.rules.view("x").quick[0].on && !desk.rules.view("x").pending_switches, "the switch does not jump back in between");
    assert!(desk.rules.for_disk().pending.is_empty(), "it is sent, and a crash must not send it again");
    desk.hear("a", GAME, BallState { look: "tv".into(), figure: 105, quick: quick(true), ..state() });
    assert!(desk.rules.saved.pending.is_empty() && desk.rules.sent.is_none());
    desk.pass(10_000);
    assert!(desk.rules.view("x").quick[0].on && desk.said.len() == 1);
}

#[test]
fn switching_twice_without_a_game_leaves_nothing_to_send() {
    let mut desk = Desk::with(Saved { quick: quick(false).unwrap(), ..Saved::default() });
    desk.rules.flip("cards", true, desk.seen.now);
    desk.rules.flip("cards", false, desk.seen.now);
    let look = desk.rules.saved.look.clone();
    desk.rules.look("tv", desk.seen.now);
    desk.rules.look(&look, desk.seen.now);
    assert!(desk.rules.saved.pending.is_empty());
}

#[test]
fn a_game_that_keeps_something_else_is_believed_after_a_while() {
    let mut desk = Desk::playing();
    desk.hear("a", GAME, BallState { quick: quick(false), ..state() });
    desk.front(Some(OTHER));
    desk.pass(2_000);
    desk.said.clear();
    desk.rules.flip("cards", true, desk.seen.now);
    desk.step();
    assert_eq!(desk.said[0].2.switches, [("cards".to_owned(), true)].into());
    assert!(desk.rules.view("x").quick[0].on);
    desk.hear("a", GAME, BallState { quick: quick(false), turn: true, ..state() });
    desk.pass(4_000);
    assert!(desk.rules.view("x").quick[0].on);
    desk.pass(1_500);
    assert!(!desk.rules.view("x").quick[0].on && desk.rules.saved.pending.is_empty());
}

#[test]
fn what_a_game_did_not_answer_goes_to_the_next_one() {
    let mut desk = Desk::playing();
    desk.hear("a", GAME, BallState { quick: quick(false), ..state() });
    desk.rules.look("tv", desk.seen.now);
    desk.pass(100);
    desk.rules.lose("a", desk.seen.now);
    desk.seen.lost_alive = Some(false);
    desk.pass(8_000);
    assert_eq!(desk.rules.for_disk().pending.look.as_deref(), Some("tv"));
    desk.said.clear();
    desk.link("b", SECOND);
    desk.hear("b", SECOND, state());
    assert_eq!(desk.said[0].2.look.as_deref(), Some("tv"));

    // With two of them the other one gets it at once.
    let mut desk = two_games();
    desk.said.clear();
    desk.rules.look("tv", desk.seen.now);
    desk.pass(100);
    desk.rules.lose("a", desk.seen.now);
    desk.step();
    assert_eq!(desk.said.iter().filter_map(|(_, id, command)| command.look.as_ref().map(|_| id.as_str())).collect::<Vec<_>>(), ["a", "b"]);
}

#[test]
fn what_the_plugin_has_saved_counts_while_no_game_tells() {
    let found = |look: &str| Found { look: look.into(), figure: 3, usual: 4, size: 84.0, alpha: 0.8, switches: vec![("cards".into(), true)] };
    let mut desk = Desk::with(Saved { quick: quick(false).unwrap(), ..Saved::default() });
    desk.rules.found(found("tv"));
    desk.step();
    assert_eq!((desk.rules.saved.look.as_str(), desk.rules.saved.usual, desk.saves), ("tv", 4, 1));
    assert!(desk.rules.saved.quick[0].on && desk.place.unwrap().width == 29 * 4);
    desk.rules.found(found("tv"));
    desk.step();
    assert_eq!(desk.saves, 1);

    let mut desk = Desk::playing();
    desk.rules.found(found("tv"));
    assert_eq!(desk.rules.saved.look, "ufo");
}

// -- The jump --------------------------------------------------------------------------------------------------------

#[test]
fn a_jump_starts_and_ends_where_it_should_and_never_leaves_the_screen() {
    let screens = [main_screen(), side_screen()];
    for (from, to) in [
        (IN_GAME, Point { x: 1844.0, y: 1008.0 }),
        (Point { x: 1800.0, y: 40.0 }, Point { x: 100.0, y: 1000.0 }),
        (Point { x: 200.0, y: 900.0 }, Point { x: 5000.0, y: 70.0 }),
    ] {
        let half = f64::from(CELLS * 3) / 2.0;
        assert_eq!(flight(from, to, 0, &screens, half), Some((from, 0.0)));
        assert!(flight(from, to, 559, &screens, half).is_some() && flight(from, to, 820, &screens, half).is_none());
        let mut before = from;
        for ms in 0..820 {
            let Some((at, _)) = flight(from, to, ms, &screens, half) else { break };
            assert!(at.y - half >= -1.0, "{at:?} is above the screen");
            assert!((at.x - before.x).hypot(at.y - before.y) < 25.0, "{before:?} {at:?}");
            before = at;
        }
        assert!((before.x - to.x).hypot(before.y - to.y) < 25.0);
    }
    // It goes up before it comes down.
    let (high, _) = flight(IN_GAME, Point { x: 1000.0, y: 486.0 }, 350, &screens, 31.5).unwrap();
    assert!((high.y - (486.0 - 170.0)).abs() < 3.0, "{high:?}");
}

// -- The small window ------------------------------------------------------------------------------------------------

#[test]
fn the_small_window_is_beside_the_ball_and_on_the_screen() {
    let screen = main_screen();
    let ball = Point { x: 1844.5, y: 600.0 };
    let place = beside(Kind::Tip, 240.0, 80.0, ball, 63.0, screen);
    assert_eq!(place, Place { x: 1844 - 31 - 14 - 240, y: 560, width: 240, height: 80 });
    let menu = beside(Kind::Menu, 240.0, 300.0, ball, 63.0, screen);
    assert_eq!((menu.x, menu.y), (place.x, 569), "its top is that of the ball");
    // At the bottom it moves up, and at the left edge it goes to the other side.
    let low = beside(Kind::Menu, 240.0, 300.0, Point { x: 1844.5, y: 1008.0 }, 63.0, screen);
    assert_eq!(low.y + low.height, 1040 - 8);
    let left = beside(Kind::Menu, 240.0, 300.0, Point { x: 60.0, y: 600.0 }, 63.0, screen);
    assert!((left.x - (60 + 31 + 14)).abs() <= 1, "{left:?}");

    let picker = beside(Kind::Picker, 800.0, 600.0, ball, 63.0, screen);
    assert_eq!(picker, Place { x: 560, y: 220, width: 800, height: 600 });
    let second = beside(Kind::Picker, 800.0, 600.0, Point { x: 3000.0, y: 600.0 }, 126.0, side_screen());
    assert_eq!(second, Place { x: 3840 - 800, y: 1040 - 600, width: 1600, height: 1200 });
    // Larger than the screen, or nonsense.
    assert_eq!(beside(Kind::Picker, 9e9, f64::NAN, ball, 63.0, screen).width, 1920);
    assert_eq!(beside(Kind::Menu, 9e9, -4.0, ball, 63.0, screen).height, 1);
}

#[test]
fn a_click_closes_the_menu_and_does_not_open_it_again() {
    let mut latch = Latch::default();
    latch.grabbed(false, 1_000);
    assert!(!latch.tapped(1_100));
    assert!(latch.opens(1_120), "a first click opens it");

    // The focus goes to nobody, and the menu is still open when the ball is clicked.
    latch.grabbed(true, 5_000);
    assert!(latch.tapped(5_100));
    assert!(!latch.opens(5_120) && latch.opens(5_130), "only this one is swallowed");

    // It closed by itself, just before the click arrived.
    latch.closed(9_000);
    latch.grabbed(false, 9_100);
    assert!(latch.tapped(9_200));
    assert!(!latch.opens(9_210));

    latch.closed(12_000);
    latch.grabbed(false, 13_000);
    assert!(!latch.tapped(13_100));
    assert!(latch.opens(13_110), "that was long ago");

    // It was dragged, which closes the menu too. The next click is a click.
    latch.grabbed(true, 20_000);
    latch.grabbed(false, 21_000);
    assert!(!latch.tapped(21_050));
    assert!(latch.opens(21_060));
}

#[test]
fn what_is_sent_has_the_names_of_the_other_side() {
    let command = Command { shown: Some(false), figure: Some(0), switches: [("hide-id".to_owned(), true)].into(), ..Command::default() };
    assert_eq!(serde_json::to_value(command).unwrap(), serde_json::json!({ "shown": false, "figure": 0, "switches": { "hide-id": true } }));
    assert_eq!(serde_json::to_value(Command::default()).unwrap(), serde_json::json!({}));
    let view = serde_json::to_value(Desk::new().rules.view("one")).unwrap();
    let mut names: Vec<&str> = view.as_object().unwrap().keys().map(String::as_str).collect();
    names.sort_unstable();
    assert_eq!(names, ["alpha", "atDesk", "cells", "figure", "inMatch", "installationId", "leave", "look", "panel",
        "pendingSwitches", "phase", "quick", "shown", "size", "speed", "turn", "usual"]);
    assert_eq!((&view["phase"], &view["leave"], &view["cells"]), (&"idle".into(), &"desk".into(), &serde_json::Value::Null));
}
