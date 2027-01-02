//! What is remembered of the ball between two runs, and what the plugin has kept in the preferences of the game.

use std::{
    collections::BTreeMap,
    path::{Path, PathBuf},
};

use serde::{Deserialize, Serialize};

use crate::domain::error::{HubError, HubResult};

const FILE: &str = "desk_ball.json";
/// A figure is 16 by 16 cells of six letters each.
const INK: usize = 16 * 16 * 6;
const MOST_FIGURES: usize = 64;
const MOST_SWITCHES: usize = 12;

// Keys, standards and limits as in Core/XingShuConfigKeys.cs of the plugin.
const LOOK: &str = "ASSIST_LOOK";
const FIGURE: &str = "ASSIST_FIGURE";
const USUAL: &str = "ASSIST_FIGURE_USUAL";
const SIZE: &str = "ASSIST_SIZE";
const ALPHA: &str = "ASSIST_ALPHA";
const DEFAULT_LOOK: &str = "duck";
const DEFAULT_SIZE: f64 = 64.0;
const DEFAULT_ALPHA: f64 = 0.9;
/// The switches the small panel has as long as the player chose no others: id, name, key and whether it is on at first.
const SWITCHES: [(&str, &str, &str, bool); 4] = [
    ("game-speed", "加速", "CONFIG_SPEED_ENABLED", false),
    ("knockback-preview", "击飞概率", "MATCH_KILL_ENABLED_V1", true),
    ("hand-monitor", "队友手牌", "HAND_CARD_ENABLED", true),
    ("hand-organizer", "手牌整理", "HAND_ORG_ENABLED", true),
];

/// Where the ball is while the game runs behind other windows.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "lowercase")]
pub enum Leave {
    #[default]
    Desk,
    Game,
}

#[derive(Clone, Debug, Default, PartialEq, Serialize, Deserialize)]
#[serde(default)]
pub struct Quick {
    pub id: String,
    pub name: String,
    pub on: bool,
}

/// Changed on the desk, and not known to have reached the game.
#[derive(Clone, Debug, Default, PartialEq, Serialize, Deserialize)]
#[serde(default)]
pub struct Pending {
    #[serde(skip_serializing_if = "Option::is_none")]
    pub look: Option<String>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub figure: Option<i64>,
    #[serde(skip_serializing_if = "BTreeMap::is_empty")]
    pub switches: BTreeMap<String, bool>,
}

impl Pending {
    pub fn is_empty(&self) -> bool {
        self.look.is_none() && self.figure.is_none() && self.switches.is_empty()
    }
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
#[serde(default)]
pub struct Saved {
    pub shown: bool,
    pub leave: Leave,
    /// The middle of the ball on the desktop, in real pixels. None as long as nobody has moved it.
    pub x: Option<f64>,
    pub y: Option<f64>,
    /// How large it was when it was put there.
    pub put_size: Option<f64>,
    pub look: String,
    /// 0 is the character that is played most, and `usual` says which one that is.
    pub figure: i64,
    pub usual: i64,
    /// In the game.
    pub size: f64,
    /// On the desktop. None as long as nobody has chosen one: then it is as large as in the game.
    pub own_size: Option<f64>,
    pub alpha: f64,
    pub quick: Vec<Quick>,
    /// The figures a game has sent so far. They have the colours of the game.
    pub cells: BTreeMap<String, String>,
    pub pending: Pending,
}

impl Default for Saved {
    fn default() -> Self {
        Self {
            shown: true,
            leave: Leave::Desk,
            x: None,
            y: None,
            put_size: None,
            look: DEFAULT_LOOK.into(),
            figure: 0,
            usual: 0,
            size: DEFAULT_SIZE,
            own_size: None,
            alpha: DEFAULT_ALPHA,
            quick: SWITCHES.iter().map(|&(id, name, _, on)| Quick { id: id.into(), name: name.into(), on }).collect(),
            cells: BTreeMap::new(),
            pending: Pending::default(),
        }
    }
}

impl Saved {
    pub fn desk_size(&self) -> f64 {
        self.own_size.unwrap_or(self.size)
    }

    pub fn keep_cells(&mut self, id: i64, cells: String) -> bool {
        let id = id.to_string();
        if !is_ink(&cells) || self.cells.get(&id) == Some(&cells) {
            return false;
        }
        while self.cells.len() >= MOST_FIGURES && !self.cells.contains_key(&id) {
            self.cells.pop_first();
        }
        self.cells.insert(id, cells);
        true
    }

    fn tidied(mut self) -> Self {
        let first = Self::default();
        if !is_look(&self.look) {
            self.look = first.look;
        }
        self.size = tidy_size(self.size);
        self.own_size = self.own_size.map(tidy_size);
        self.put_size = self.put_size.map(tidy_size);
        self.alpha = tidy_alpha(self.alpha);
        self.x = self.x.filter(|v| v.is_finite());
        self.y = self.y.filter(|v| v.is_finite());
        self.cells.retain(|_, cells| is_ink(cells));
        self.quick = tidy_quick(self.quick);
        self.pending.look = self.pending.look.filter(|look| is_look(look));
        self
    }
}

pub fn is_look(id: &str) -> bool {
    !id.is_empty() && id.len() <= 24 && id.bytes().all(|b| b.is_ascii_lowercase() || b.is_ascii_digit() || b == b'-')
}

pub fn is_ink(cells: &str) -> bool {
    cells.len() == INK && cells.bytes().all(|b| b.is_ascii_hexdigit() || b == b'.')
}

pub fn tidy_size(size: f64) -> f64 {
    if size.is_finite() && size > 0.0 { size.clamp(36.0, 200.0) } else { DEFAULT_SIZE }
}

pub fn tidy_alpha(alpha: f64) -> f64 {
    if alpha.is_finite() && alpha > 0.0 { alpha.clamp(0.2, 1.0) } else { DEFAULT_ALPHA }
}

pub fn tidy_quick(mut quick: Vec<Quick>) -> Vec<Quick> {
    quick.retain(|one| !one.id.is_empty() && one.id.len() <= 64);
    quick.truncate(MOST_SWITCHES);
    for one in &mut quick {
        one.name = one.name.chars().filter(|c| !c.is_control()).take(40).collect();
    }
    quick
}

pub fn file(dir: &Path) -> PathBuf {
    dir.join(FILE)
}

/// A file that cannot be read counts as none.
pub fn load(file: &Path) -> Saved {
    std::fs::read(file)
        .ok()
        .and_then(|bytes| serde_json::from_slice::<Saved>(&bytes).ok())
        .map(Saved::tidied)
        .unwrap_or_default()
}

pub fn store(file: &Path, bytes: &[u8]) -> HubResult<()> {
    crate::mod_resources::atomic_write(file, bytes)
}

pub fn bytes(saved: &Saved) -> HubResult<Vec<u8>> {
    serde_json::to_vec_pretty(saved).map_err(|e| HubError::storage_error(e.to_string()))
}

/// What the plugin has saved by itself. The player may have changed it in a game that no launcher has seen.
#[derive(Clone, Debug, PartialEq)]
pub struct Found {
    pub look: String,
    pub figure: i64,
    pub usual: i64,
    pub size: f64,
    pub alpha: f64,
    pub switches: Vec<(&'static str, bool)>,
}

/// Only ever reads. Unity writes its own values over everything else when the game closes.
pub fn read(executable: &Path) -> Option<Found> {
    use winreg::{RegKey, enums::{HKEY_CURRENT_USER, KEY_READ}};
    let product = product_of(executable)?;
    let key = RegKey::predef(HKEY_CURRENT_USER).open_subkey_with_flags(format!(r"Software\feimo\{product}"), KEY_READ).ok()?;
    parse(key.enum_values().flatten().map(|(name, value)| (name, value.bytes)))
}

/// Unity names the key after the product, and so the folder next to the program: `<product>_Data`.
fn product_of(executable: &Path) -> Option<String> {
    let root = executable.parent()?;
    let own = executable.file_stem()?.to_str()?.to_owned();
    if root.join(format!("{own}_Data")).is_dir() {
        return Some(own);
    }
    std::fs::read_dir(root).ok()?.flatten().filter(|entry| entry.path().is_dir()).find_map(|entry| {
        entry.file_name().to_str()?.strip_suffix("_Data").map(str::to_owned)
    })
}

/// Values are named `<key>_h<hash>`. None if the plugin has never saved anything.
fn parse(values: impl Iterator<Item = (String, Vec<u8>)>) -> Option<Found> {
    let mut known: BTreeMap<String, (bool, Vec<u8>)> = BTreeMap::new();
    for (name, value) in values {
        let name = name.rsplit_once("_h").map_or(name.as_str(), |(key, _)| key);
        // The plugin had another name once. What it has saved since then counts.
        let (current, key) = match (name.strip_prefix("XINGSHU_"), name.strip_prefix("APX_")) {
            (Some(key), _) => (true, key),
            (_, Some(key)) => (false, key),
            _ => continue,
        };
        if current || !known.get(key).is_some_and(|(newer, _)| *newer) {
            known.insert(key.to_owned(), (current, value));
        }
    }
    if known.is_empty() {
        return None;
    }
    let raw = |key: &str| known.get(key).map(|(_, value)| value.as_slice());
    let whole = |key: &str| raw(key).and_then(|v| v.get(..4)).map(|v| i64::from(i32::from_le_bytes([v[0], v[1], v[2], v[3]])));
    // Unity keeps a number with a fraction in eight bytes, though the registry calls it a DWORD.
    let fraction = |key: &str| raw(key).and_then(|v| <[u8; 8]>::try_from(v).ok()).map(f64::from_le_bytes);
    let text = |key: &str| raw(key).and_then(|v| std::str::from_utf8(v).ok()).map(|v| v.trim_matches('\0').trim().to_owned());
    Some(Found {
        look: text(LOOK).filter(|look| is_look(look)).unwrap_or_else(|| DEFAULT_LOOK.into()),
        figure: whole(FIGURE).unwrap_or(0).max(0),
        usual: whole(USUAL).unwrap_or(0).max(0),
        size: tidy_size(fraction(SIZE).unwrap_or(DEFAULT_SIZE)),
        alpha: tidy_alpha(fraction(ALPHA).unwrap_or(DEFAULT_ALPHA)),
        switches: SWITCHES.iter().map(|&(id, _, key, on)| (id, whole(key).map_or(on, |v| v != 0))).collect(),
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    fn dword(value: i32) -> Vec<u8> {
        value.to_le_bytes().to_vec()
    }

    #[test]
    fn preferences_are_read_the_way_unity_writes_them() {
        let found = parse([
            ("XINGSHU_ASSIST_LOOK_h3082893179".to_owned(), b"ufo\0".to_vec()),
            ("XINGSHU_ASSIST_FIGURE_h3423276598".to_owned(), dword(0)),
            ("XINGSHU_ASSIST_FIGURE_USUAL_h2646087191".to_owned(), dword(122)),
            ("XINGSHU_ASSIST_SIZE_h3082975801".to_owned(), 80f64.to_le_bytes().to_vec()),
            ("XINGSHU_HAND_CARD_ENABLED_h1".to_owned(), dword(0)),
            ("UnityGraphicsQuality_h1669003810".to_owned(), dword(5)),
        ].into_iter()).unwrap();
        assert_eq!((found.look.as_str(), found.figure, found.usual), ("ufo", 0, 122));
        assert_eq!((found.size, found.alpha), (80.0, 0.9));
        assert_eq!(found.switches, [("game-speed", false), ("knockback-preview", true), ("hand-monitor", false), ("hand-organizer", true)]);
    }

    #[test]
    fn the_earlier_name_of_a_key_counts_only_without_the_present_one() {
        let old = ("APX_CONFIG_SPEED_ENABLED_h2695917627".to_owned(), dword(1));
        let new = ("XINGSHU_CONFIG_SPEED_ENABLED_h3956607876".to_owned(), dword(0));
        let speed = |values: Vec<(String, Vec<u8>)>| parse(values.into_iter()).unwrap().switches[0].1;
        assert!(speed(vec![old.clone()]));
        assert!(!speed(vec![old.clone(), new.clone()]));
        assert!(!speed(vec![new, old]));
        assert_eq!(parse([("UnityGraphicsQuality_h1".to_owned(), dword(5))].into_iter()), None);
    }

    #[test]
    fn a_broken_value_does_not_stop_the_others() {
        let found = parse([
            ("XINGSHU_ASSIST_LOOK_h1".to_owned(), vec![0xff, 0xfe, 0]),
            ("XINGSHU_ASSIST_FIGURE_h1".to_owned(), vec![1]),
            ("XINGSHU_ASSIST_SIZE_h1".to_owned(), f64::NAN.to_le_bytes().to_vec()),
            ("XINGSHU_ASSIST_FIGURE_USUAL_h1".to_owned(), dword(105)),
        ].into_iter()).unwrap();
        assert_eq!((found.look.as_str(), found.figure, found.usual, found.size), ("duck", 0, 105, 64.0));
    }

    #[test]
    fn the_product_is_named_by_the_data_folder() {
        let temp = tempfile::tempdir().unwrap();
        let exe = temp.path().join("AstralParty_CN.exe");
        assert_eq!(product_of(&exe), None);
        std::fs::create_dir(temp.path().join("Renamed_Data")).unwrap();
        assert_eq!(product_of(&exe).as_deref(), Some("Renamed"));
        std::fs::create_dir(temp.path().join("AstralParty_CN_Data")).unwrap();
        assert_eq!(product_of(&exe).as_deref(), Some("AstralParty_CN"));
    }

    #[test]
    fn what_was_saved_comes_back_and_a_broken_file_counts_as_none() {
        let temp = tempfile::tempdir().unwrap();
        let path = file(temp.path());
        assert_eq!(load(&path), Saved::default());

        let mut saved = Saved { shown: false, leave: Leave::Game, x: Some(1800.5), y: Some(-20.0), look: "mug".into(), figure: 105, own_size: Some(84.0), ..Saved::default() };
        assert!(saved.keep_cells(105, "......".repeat(256)));
        assert!(!saved.keep_cells(105, "......".repeat(256)), "nothing new");
        assert!(!saved.keep_cells(106, "0E0B15".into()), "not a whole figure");
        saved.pending.switches.insert("game-speed".into(), true);
        store(&path, &bytes(&saved).unwrap()).unwrap();
        assert_eq!(load(&path), saved);
        assert!(std::fs::read_to_string(&path).unwrap().contains(r#""leave": "game""#));

        for broken in ["", "{", "[]", r#"{"leave":"nowhere"}"#] {
            std::fs::write(&path, broken).unwrap();
            assert_eq!(load(&path), Saved::default(), "{broken}");
        }
        std::fs::write(&path, r#"{"shown":false,"size":4000,"alpha":null}"#).unwrap();
        assert_eq!(load(&path), Saved::default());
        std::fs::write(&path, r#"{"shown":false,"size":4000,"own_size":4,"look":"../x"}"#).unwrap();
        let tidied = load(&path);
        assert_eq!((tidied.shown, tidied.size, tidied.own_size, tidied.look.as_str(), tidied.quick.len()), (false, 200.0, Some(36.0), "duck", 4));
    }

    #[test]
    fn only_so_many_figures_are_kept() {
        let mut saved = Saved::default();
        for id in 0..200 {
            assert!(saved.keep_cells(id, "0E0B15".repeat(256)));
        }
        assert_eq!(saved.cells.len(), MOST_FIGURES);
        assert!(saved.cells.contains_key("199"));
    }
}
