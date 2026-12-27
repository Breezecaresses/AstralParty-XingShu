import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import { runInNewContext } from 'node:vm';
import { gameCatalog, plainGameText, libraryCharacterName, isPreviewCharacter } from '../shared/gameLibrary.ts';
import { replayChipIcon } from '../pages/player/replay/replayChipIcons.ts';
import statusTable from '../shared/gameStatuses.generated.json' with { type: 'json' };

const source = readFileSync(new URL('../xs/launcher/data/codex/art.tsx', import.meta.url), 'utf8');
function slice(text: string, start: string, end: string) {
  const from = text.indexOf(start), to = text.indexOf(end, from + 1);
  assert.ok(from !== -1 && to > from);
  return text.slice(from, to);
}

// Filtering can move the picker without a click. A temporary version is scoped
// to the actual catalog entry, including an explicit switch back to the original.
const cardsPage = readFileSync(new URL('../xs/launcher/data/codex/CardsPage.tsx', import.meta.url), 'utf8');
const versions = runInNewContext(stripTypeScriptTypes(slice(cardsPage, 'const entryOf =', 'const cardShelf =')) +
  '\n({ entryOf, shownEntry })');
const alternate = gameCatalog.altArts.find(art => art.id === 13020001)!;
const laser = gameCatalog.cards.find(card => card.id === alternate.cardId)!;
const firstType = gameCatalog.cards.find(card => card.type === 1)!;
assert.notEqual(laser.type, firstType.type);
const owner = versions.entryOf(laser);
const filtered = versions.entryOf(firstType);
const selectedArt = { owner, art: alternate };
assert.equal(versions.shownEntry(owner, selectedArt).art, alternate);
assert.equal(versions.shownEntry(filtered, selectedArt), filtered);
const artTile = versions.entryOf(laser, alternate);
const original = { owner: artTile, art: null };
assert.equal(versions.shownEntry(artTile, original).art, null);
const otherArt = gameCatalog.altArts.find(art => art.id !== alternate.id)!;
const otherTile = versions.entryOf(gameCatalog.cards.find(card => card.id === otherArt.cardId), otherArt);
assert.equal(versions.shownEntry(otherTile, original).art, otherArt);
assert.match(cardsPage, /picked && shownEntry\(picked, version\)/);
assert.match(cardsPage, /setVersion\(\{ owner: picked, art \}\)/);

const code = [
  slice(source, 'export type CodexCharacter', 'function statusesIn('),
  slice(source, 'type Book =', 'const kept ='),
  slice(source, 'function neighbour(', 'export function CodexCell('),
].join('\n').replace(/^export /gm, '');
let focused = '';
const api = runInNewContext(stripTypeScriptTypes(code) +
  '\n({ everything, search, ranked, pieces, uniqueNames, neighbour, useCells });', {
  gameCatalog, plainGameText, libraryCharacterName, statusTable, replayChipIcon,
  useState: () => [focused, (key: string) => { focused = key; }],
  useRef: () => ({ current: null }), useCallback: (fn: unknown) => fn, useLayoutEffect() {},
});

// Compare the index with a direct scan of the original texts. Name hits
// always come first, ties stay in catalog order, and hints keep their case.
type Line = { id: number; part: string; names: string[]; texts: string[] };
const catalog: Line[] = api.everything();
const parts = new Set(catalog.map(line => line.part));
assert.equal(parts.size, 7);
assert.equal(catalog.filter(line => line.part === 'card').length, gameCatalog.cards.length);
const loose = (name: string) => name.toLowerCase().replace(/[\s\-—·・：:“”"'()（）【】]/g, '');
const names = new Map(gameCatalog.cards.map(card => [card.id, [card.name, card.number].map(loose)]));
for (const line of catalog) {
  if (line.part === 'card') assert.deepEqual(Array.from(line.names), names.get(line.id));
}
for (const raw of ['符卡福', '符卡-福', '【标记】', '标记', '击', '1', 'A', 'Hp', '—', String(catalog[0].id), 'not-a-real-item']) {
  const needle = raw.toLowerCase(), bare = loose(needle);
  const hits = api.search(needle);
  for (const part of parts) {
    const rows = catalog.filter(line => line.part === part);
    const expected = new Map<number, string>();
    for (const row of rows) {
      if (String(row.id) === needle || (bare && row.names.some(name => name.includes(bare)))) {
        expected.set(row.id, '');
      } else {
        const match = row.texts.find(text => text.toLowerCase().includes(needle));
        if (match) expected.set(row.id, match);
      }
    }
    assert.deepEqual(new Map(hits[part]), expected, raw + ' ' + part);
    const sorted = rows.filter(row => expected.has(row.id))
      .sort((a, b) => Number(!!expected.get(a.id)) - Number(!!expected.get(b.id)));
    assert.deepEqual(Array.from(api.ranked(rows, hits[part])), Array.from(sorted));
    assert.equal(api.ranked(rows), rows);
  }
}
assert.equal(api.everything(), catalog);
assert.equal(api.uniqueNames([1, 2, 3].map(id => ({ id, name: 'same' }))).get('same'), null);
const card = gameCatalog.cards[0];
assert.equal(api.pieces('[Astral=Card:' + card.id + '][/Astral]')[0].name, card.name);

let layoutReads = 0;
const grid = Array.from({ length: 19 }, (_, i) => ({
  dataset: { cell: String(i) },
  get offsetHeight() { layoutReads++; return 36; },
  getBoundingClientRect: () => ({ left: (i % 5) * 55, top: Math.floor(i / 5) * 48, width: 40, height: 36 }),
  focus: () => { focused = String(i); },
}));
for (const [from, key, to] of [[6, 'ArrowUp', 1], [6, 'ArrowRight', 7], [6, 'ArrowLeft', 5],
  [6, 'ArrowDown', 11], [4, 'ArrowRight', -1], [5, 'ArrowLeft', -1], [14, 'ArrowDown', 18]] as const) {
  layoutReads = 0;
  assert.equal(api.neighbour(grid[from], grid, key), grid[to]);
  assert.ok(layoutReads <= 1);
}
const render = () => api.useCells(grid.map(row => row.dataset.cell), '1');
const cells = render();
assert.equal(cells.cell('1').tabIndex, 0);
assert.equal(cells.cell('1').onFocus, cells.cell('2').onFocus);
cells.cell('2').onFocus({ currentTarget: grid[2] });
assert.equal(render().cell('2').tabIndex, 0);
assert.equal(render().cell('1').tabIndex, -1);
cells.area.ref.current = { querySelectorAll: () => grid };
for (const [key, next] of [['Home', '0'], ['End', '18'], ['ArrowDown', '7']]) {
  cells.area.onKeyDown({ key, target: grid[2], preventDefault() {} });
  assert.equal(focused, next);
}

// The shell restores scroll first. A delayed reveal must yield to newer input.
{
  const events: string[] = [];
  const tasks = new Map<number, () => void>();
  const listeners = new Map<string, () => void>();
  let task = 0, cleanup = () => {};
  const schedule = (fn: () => void) => { tasks.set(++task, fn); return task; };
  const clear = (id: number) => tasks.delete(id);
  const run = () => { const batch = [...tasks.values()]; tasks.clear(); batch.forEach(fn => fn()); };
  const shell = { matches: (selector: string) => selector === '.xs-shell-content', getBoundingClientRect: () => ({ top: 0, bottom: 200 }) };
  const body = {};
  const doc = { activeElement: body, body };
  const hook = runInNewContext(stripTypeScriptTypes(slice(source, 'function neighbour(', 'export function CodexCell(')
    .replace('export ', '')) + '\nuseCells', {
    useState: () => ['', () => {}], useRef: () => ({ current: null }), useCallback: (fn: unknown) => fn,
    useLayoutEffect: (fn: () => () => void) => { cleanup = fn(); },
    document: doc, CSS: { escape: (key: string) => key }, getComputedStyle: () => ({ scrollMarginTop: '0px' }),
    requestAnimationFrame: schedule, cancelAnimationFrame: clear,
    window: {
      setTimeout(fn: () => void, delay: number) { assert.equal(delay, 80); return schedule(fn); },
      clearTimeout: clear,
      addEventListener(name: string, fn: () => void) { listeners.set(name, fn); },
      removeEventListener(name: string, fn: () => void) { if (listeners.get(name) === fn) listeners.delete(name); },
    },
  });
  const entries = Array.from({ length: 6 }, (_, i) => ({
    dataset: { cell: String(i) }, closest: () => shell, matches: () => false,
    getBoundingClientRect: () => ({ left: 0, top: i * 100, bottom: i * 100 + 80, height: 80, width: 100 }),
    focus() { doc.activeElement = this; events.push('focus-' + i); },
    scrollIntoView: () => events.push('scroll-' + i),
  }));
  const box = { querySelectorAll: () => entries, querySelector: (selector: string) => entries[Number(selector.split('"')[1])] };
  const navigation = hook(entries.map(row => row.dataset.cell), '');
  navigation.area.ref.current = box;
  navigation.comeBack('5');
  navigation.area.onKeyDown({ key: 'ArrowDown', target: entries[0], preventDefault() {} });
  run();
  assert.deepEqual(events.splice(0), ['focus-1'], 'a newer arrow wins over the delayed return');
  navigation.reveal('5', { focus: true });
  doc.activeElement = { matches: () => false };
  run();
  assert.deepEqual(events.splice(0), [], 'never steal focus from search');
  for (let i = 0; i < 24; i++) navigation.reveal(i % 2 ? '4' : '5', { focus: true });
  assert.equal(tasks.size, 1, 'coalesce repeated navigation into one layout read');
  doc.activeElement = shell;
  run();
  assert.deepEqual(events.splice(0), ['scroll-4', 'focus-4']);
  navigation.comeBack('5');
  run();
  assert.deepEqual(events.splice(0), ['focus-5', 'scroll-5']);
  for (const action of ['wheel', 'pointerdown', 'keydown']) {
    navigation.comeBack('4');
    listeners.get(action)?.();
    run();
    assert.deepEqual(events.splice(0), []);
  }
  navigation.reveal('5', { focus: true });
  navigation.area.ref.current = { ...box };
  run();
  assert.deepEqual(events.splice(0), [], 'do not redirect a replacement grid');
  navigation.comeBack('5');
  const late = [...tasks.values()][0];
  cleanup();
  assert.equal(tasks.size, 0);
  assert.equal(listeners.size, 0);
  navigation.area.ref.current = null;
  navigation.reveal('4');
  navigation.area.ref.current = box;
  late();
  run();
  assert.deepEqual(events.splice(0), ['scroll-4'], 'opening a currently filtered-out list still works');
  assert.equal(listeners.size, 0);
}

// Different heights, fractional scaling and the gap before effect-only hits.
let boundsRead = 0;
function wall(count: number, columns: number, split: number, scale: number, rows: boolean) {
  let col = 0, top = -23.125, tallest = 0;
  return Array.from({ length: count }, (_, i) => {
    if (col === columns || i === split) {
      top += tallest + (i === split ? 64 : 4) * scale;
      tallest = col = 0;
    }
    const height = rows ? 78 + (i - col) % 4 * 13.25 : 168 + i % 3 * 10;
    const width = (rows ? 348 : 132.25) * scale;
    const box = { top, left: 12 + col++ * (width + 4), width, height: height * scale };
    tallest = Math.max(tallest, box.height);
    return {
      box, offsetHeight: Math.round(height),
      matches: (selector: string) => selector.includes(rows ? '.xs-codex-rows' : '.xs-codex-grid'),
      getBoundingClientRect() { boundsRead++; return box; },
    };
  });
}
type Spot = ReturnType<typeof wall>[number];
function reference(from: Spot, cells: Spot[], key: string) {
  let best: Spot | undefined, least = Infinity;
  for (const other of cells) {
    const dx = other.box.left + other.box.width / 2 - (from.box.left + from.box.width / 2);
    const dy = other.box.top + other.box.height / 2 - (from.box.top + from.box.height / 2);
    const [ahead, aside] = key === 'ArrowUp' ? [-dy, dx] : key === 'ArrowDown' ? [dy, dx]
      : key === 'ArrowLeft' ? [-dx, dy] : [dx, dy];
    if (ahead < 8 || (/Left|Right/.test(key) && Math.abs(aside) > from.offsetHeight / 2)) continue;
    const far = ahead + 3 * Math.abs(aside);
    if (far < least) [best, least] = [other, far];
  }
  return best;
}
function compare(cells: Spot[]) {
  for (const from of cells) for (const key of ['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight']) {
    assert.equal(api.neighbour(from, cells, key), reference(from, cells, key));
  }
}
for (const cols of [1, 2, 3, 5, 8]) {
  for (const scale of [0.45, 1, 1.25]) {
    compare(wall(100, cols, 35, scale, true));
    compare(wall(79, cols, 13, scale, false));
  }
}
const tie = wall(3, 2, -1, 1, true);
tie[2].box.left = (tie[0].box.left + tie[1].box.left) / 2;
assert.equal(api.neighbour(tie[2], tie, 'ArrowUp'), tie[0], 'reverse scans still break ties by DOM order');
const unordered = wall(19, 4, 9, 1, true).reverse();
unordered[0].matches = () => false;
compare(unordered);
for (const cols of [1, 2, 3]) {
  const chips = wall(100, cols, -1, 1, true);
  boundsRead = 0;
  for (let i = 0; i < 24; i++) api.neighbour(chips[i * cols], chips, 'ArrowDown');
  assert.ok(boundsRead <= 24 * (2 * cols + 2), 'read only nearby rows, got ' + boundsRead);
}

// Run the chips page up to JSX to catch repeated scans as focus moves.
const chipPage = readFileSync(new URL('../xs/launcher/data/codex/ChipsPage.tsx', import.meta.url), 'utf8');
const setup = slice(chipPage, 'export function ChipsPage()', '  return (');
const chips: { id: number; quality?: number }[] = gameCatalog.chips;
let selected = chips[0].id, quality = 'all', zh = true, scans = 0, index = 0;
let hits: { chip: Map<number, string> } | undefined;
const modFor = (id: number) => (candidate: number) => {
  scans++;
  return id === candidate ? { id } : null;
};
const mods = { pick: modFor(chips[0].id), onlyReplaced: false };
const memo: { deps: unknown[]; value: unknown }[] = [];
function useMemo(fn: () => unknown, deps: unknown[]) {
  const i = index++;
  if (!memo[i] || deps.some((v, k) => !Object.is(v, memo[i].deps[k]))) memo[i] = { deps, value: fn() };
  return memo[i].value;
}
const runPage = runInNewContext(stripTypeScriptTypes(setup.replace('export ', '') +
  'return { visible, replaced, shown, shownMod, cells }; }\nChipsPage;'), {
  chips, maps: gameCatalog.maps, ranked: api.ranked, useCells: api.useCells,
  useCodex: () => ({ zh, hits, needle: hits ? 'x' : '' }), useArtMods: () => mods, usePicked() {},
  useKept: (key: string) => key === 'chips.selected' ? [selected, (id: number) => { selected = id; }] : [quality],
  useMemo,
});
const draw = () => { index = 0; return runPage(); };
const rows = chips.map((chip, i) => ({
  dataset: { cell: String(chip.id) },
  getBoundingClientRect: () => ({ left: 0, top: i * 48, width: 400, height: 48 }),
  focus: () => { focused = String(chip.id); },
}));
focused = '';
const firstPage = draw();
assert.equal(firstPage.shownMod.id, chips[0].id);
let current = firstPage;
scans = 0;
for (let i = 0; i < 24; i++) {
  current.cells.area.ref.current = { querySelectorAll: () => rows };
  current.cells.area.onKeyDown({ key: 'ArrowDown', target: rows[i], preventDefault() {} });
  current = draw();
  assert.equal(current.shown.id, chips[i + 1].id);
  assert.equal(current.cells.cell(String(chips[i].id)).tabIndex, -1);
  assert.equal(current.cells.cell(String(chips[i + 1].id)).tabIndex, 0);
}
assert.ok(scans <= 24, 'a focus move only needs the selected override, got ' + scans + ' lookups');
assert.equal(current.visible, firstPage.visible);
assert.equal(current.replaced, firstPage.replaced);
zh = false;
assert.equal(draw().shown.id, selected);
mods.onlyReplaced = true;
assert.equal(draw().shown.id, chips[0].id);
mods.pick = modFor(chips[1].id);
assert.equal(draw().shownMod.id, chips[1].id, 'switching folder replaces the old override index');
mods.onlyReplaced = false;
hits = { chip: new Map([[chips[0].id, 'x'], [chips[1].id, '']]) };
assert.deepEqual(Array.from(draw().visible, (row: typeof chips[number]) => row.id), [chips[1].id, chips[0].id]);
quality = String(chips[0].quality);
assert.deepEqual(Array.from(draw().visible), [chips[1], chips[0]].filter(row => row.quality === Number(quality)));
hits = undefined;
quality = 'all';
assert.equal(draw().shown.id, selected);
assert.match(chipPage, /const ChipRow = memo\(/);
assert.match(chipPage, /select=\{setSelected\}/);

// Character arrows move focus without navigating. Keep the same callback,
// artwork and progress inputs for every tile except the two tab stops.
const gallery = readFileSync(new URL('../xs/launcher/data/codex/CharactersPage.tsx', import.meta.url), 'utf8');
const characters = gameCatalog.characters;
const gallerySetup = slice(gallery, 'export function CharactersPage()', '  if (detail) {');
const params = new URLSearchParams();
const visits: [string, boolean][] = [];
const setParams = ({ id }: { id: string }, { replace }: { replace: boolean }) => visits.push([id, replace]);
let galleryMods = { pick: modFor(characters[0].id), onlyReplaced: false, channel: 'STEAM_CN' };
let filter = 'all';
let progress: { id: number; level: number; skin: number }[] | undefined;
const galleryPage = runInNewContext(stripTypeScriptTypes((slice(source, 'function neighbour(', 'export function CodexCell(') +
  gallerySetup + 'return { visible, open, cells, heroes, mods, zh }; }\nCharactersPage;').replaceAll('export ', '')), {
  characters, isPreviewCharacter, ranked: api.ranked, useCodex: () => ({ zh, needle: '' }),
  useLibrary: () => ({ account: { snapshot: { heroes: progress } } }), useArtMods: () => galleryMods,
  useKept: () => [filter], useSearchParams: () => [params, setParams], usePluginGate() {}, useCameBack() {},
  useRef: () => ({ current: null }), useEffect() {}, useLayoutEffect() {}, useMemo,
  useCallback: (fn: unknown, deps: unknown[]) => useMemo(() => fn, deps),
  useState: () => [focused, (key: string) => { focused = key; }],
});
memo.length = 0;
focused = '';
const showGallery = () => { index = 0; return galleryPage(); };
let wallState = showGallery(), changed = 0;
for (const character of characters.slice(1, 25)) {
  const cell = String(character.id);
  wallState.cells.cell(cell).onFocus({ currentTarget: { dataset: { cell } } });
  const next = showGallery();
  assert.equal(next.open, wallState.open);
  assert.equal(next.heroes, wallState.heroes);
  assert.equal(next.visible, wallState.visible);
  for (const { id } of characters) {
    const before = wallState.cells.cell(String(id)), after = next.cells.cell(String(id));
    assert.equal(after.onFocus, before.onFocus);
    if (after.tabIndex !== before.tabIndex) changed++;
  }
  wallState = next;
}
assert.equal(changed, 48);
assert.equal(visits.length, 0);
wallState.open(characters[0].id);
wallState.open(characters[1].id, true);
assert.deepEqual(visits, [[String(characters[0].id), false], [String(characters[1].id), true]]);
zh = !zh;
assert.notEqual(showGallery().zh, wallState.zh);
galleryMods = { ...galleryMods, onlyReplaced: true };
assert.deepEqual(Array.from(showGallery().visible), [characters[0]]);
galleryMods = { ...galleryMods, channel: 'TAPTAP', pick: modFor(characters[1].id) };
assert.deepEqual(Array.from(showGallery().visible), [characters[1]]);
galleryMods = { ...galleryMods, onlyReplaced: false };
filter = 'owned';
progress = [{ id: characters[2].id, level: 2, skin: 1 }];
assert.deepEqual(Array.from(showGallery().visible), [characters[2]]);
filter = 'preview';
assert.deepEqual(Array.from(showGallery().visible), characters.filter(isPreviewCharacter));
assert.match(gallery, /const CharacterTile = memo\(/);
assert.match(gallery, /onClick=\{\(\) => open\(character.id\)\}/);
console.log('PASS codex search, ranking, focus and grid navigation across', catalog.length, 'entries');
