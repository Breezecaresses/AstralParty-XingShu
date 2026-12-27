import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import { runInNewContext } from 'node:vm';
import { personalStats } from '../shared/personalStats.ts';
import { cloudMatchesAccount, homeCareer, localDetailArgs, mergeCloudLibrary } from '../shared/cloudLibrary.ts';
import { accountKey, type LibraryAccount, type PlayedMatch } from '../shared/gameLibrary.ts';
import { matchMillis, newestFirst } from '../shared/matchTime.ts';
import { matchResult, validReplayId } from '../shared/matchResults.ts';

const recent = { time: 1_700_000_000, rank: 1, heroId: 7, mapId: 1, index: 0, replayId: '1234567890123456', version: 'x' };
const prior = { ...recent, time: 1_699_999_999_000, rank: 2, heroId: 8, replayId: '1234567890123457' };
const noon = new Date(2026, 8, 2, 12).getTime() / 1000;
const thousand = Array.from({ length: 1000 }, (_, i) => ({ ...recent, time: noon - i, index: i }));
let decisions = 0;
const modes = [{ get id() { decisions++; return 1; }, group: 2 }];
const tally = personalStats(thousand, modes);
assert.equal(tally.byMode[0].matches, 1000);
assert.equal(tally.byHero[0].wins, 1000);
assert.equal(decisions, 1, 'a repeated mode and rank only need one classification');
const placements = thousand.map((row, i) => ({ ...row, rank: i % 4 + 1 }));
decisions = 0;
const combined = personalStats(placements, modes);
assert.equal(decisions, 4);
assert.equal(combined.wins, 250);
assert.equal(combined.decided, 1000);
assert.equal(combined.averagePvpRank, 2.5);
assert.equal(personalStats(placements, [{ id: 1, group: 1 }]).decided, 0, 'mode lookup stays local to this call');
assert.equal(personalStats([recent, { ...recent, mapId: 2 }], [...modes, { id: 2, group: 2 }]).decided, 1,
  'an identical rank in another mode can mean a tutorial');
const mixed = personalStats([prior, recent], modes);
assert.equal(mixed.firstTime, prior.time);
assert.equal(mixed.lastTime, recent.time);
assert.deepEqual(mixed.recentHeroIds, [8, 7]);
assert.equal(mixed.byHero[0].id, recent.heroId);
assert.equal(mixed.currentStreak?.outcome, 'win');

function account(platform: string, matches: PlayedMatch[]): LibraryAccount {
  return { platform, role: 'MAIN', observedAt: '2026-01-01', source: 'fixture',
    snapshot: { playerId: 42, name: 'test', level: 1, exp: 0, heroes: [], skins: [], altArts: [], matches } };
}
const local = account('STEAM_CN', [recent]);
const global = account('STEAM_GLOBAL', [{ ...recent, replayId: '1234567890123458' }]);
const cloud = { ...account('PHONE_CN', [prior]), official: { inventory: [],
  career: { matches: 50, wins: 3, heroes: 0, adorns: 0, skins: 0 } } };
assert.equal(homeCareer([global, local], cloud, '42')?.last?.time, recent.time);
assert.equal(homeCareer([], { ...cloud, snapshot: { ...cloud.snapshot, matches: [prior, recent] } }, '42')?.last, recent);
const full = mergeCloudLibrary([global, local], cloud)[1];
assert.deepEqual(full.snapshot.matches?.map(m => m.time), [recent.time, prior.time]);
assert.equal(localDetailArgs(full, full.snapshot.matches![0])?.time, recent.time, 'retain original seconds for native lookup');
assert.equal(localDetailArgs(full, full.snapshot.matches![1])?.time, prior.time);
const unsorted = Object.freeze([prior, recent]);
const ordered = newestFirst(unsorted);
assert.deepEqual(ordered, [recent, prior]);
assert.equal(newestFirst(ordered), ordered);
const sameTime = { ...recent, time: recent.time * 1000, mapId: 3, replayId: '1234567890123459' };
const tied = [recent, sameTime, prior];
assert.equal(newestFirst(tied), tied, 'ties keep their original order');

// Exercise the real page logic without mounting a window or loading game assets.
const source = readFileSync(new URL('../xs/launcher/data/MatchesPage.tsx', import.meta.url), 'utf8');
const sidebar = readFileSync(new URL('../xs/launcher/data/RecordSide.tsx', import.meta.url), 'utf8');
const header = source.slice(source.indexOf('  const summary ='), source.indexOf('  // 结果对不上'));
const trend = sidebar.slice(sidebar.indexOf('  const recent = useMemo('), sidebar.indexOf('  const rate = stats.'));
const recentRows = runInNewContext(stripTypeScriptTypes('(records) => { const reviewed = records;\n' +
  header + '\nconst stats = summary;\n' + trend + '\nreturn { stats, recent }; }'), {
  useMemo: (fn: () => unknown) => fn(), personalStats, matchResult, gameCatalog: { modes },
});
decisions = 0;
const side = recentRows(placements);
assert.equal(decisions, 14, 'four classifications and only the ten clickable recent matches');
assert.equal(side.stats.wins, combined.wins);
for (let i = 0; i < 10; i++) assert.equal(side.recent[i].match, placements[9 - i]);
const unknown = { ...recent, rank: 0 };
const sparse = recentRows([unknown, placements[0], unknown, placements[1], unknown]);
assert.equal(sparse.recent.length, 2);
assert.equal(sparse.recent[0].match, placements[1]);
assert.equal(sparse.recent[1].match, placements[0]);
assert.equal(recentRows([unknown]).recent.length, 0);
const helpers = source.slice(source.indexOf('function byDay('), source.indexOf('/** 离开时'));
const arrival = source.slice(source.indexOf('    const want = wanted.current;'), source.indexOf('  }, [records, matchKey, library'));
const { byDay, fromHome, neighbours, arrive } = runInNewContext(stripTypeScriptTypes(helpers +
  '\nfunction arrive(library, wanted, owner, records, setSelection, setView = () => {}, phase = "ready") { ' +
  arrival + '\n}\n({ byDay, fromHome, neighbours, arrive })'), {
  dayWords: (time: number) => new Date(matchMillis(time)).toDateString(), PAGE_SIZE: 30, FRESH: {},
  validReplayId, matchMillis, cloudMatchesAccount, accountKey, matchKey: (r: PlayedMatch) => r.replayId,
});
const legacy = { uid: '42', time: recent.time, heroId: recent.heroId };
assert.equal(fromHome(tied, legacy), undefined, 'an ambiguous old link cannot guess');
assert.equal(fromHome(tied, { ...legacy, mapId: 3 }), sameTime);
assert.equal(fromHome(tied, { ...legacy, replayId: prior.replayId }), prior, 'replay ID survives a correction');
assert.equal(fromHome(tied, { ...legacy, replayId: '9999999999999999' }), undefined);
assert.equal(neighbours(tied, recent).older, prior);
assert.equal(neighbours(tied, sameTime).newer, undefined);
assert.equal(neighbours(tied, prior).newer, sameTime);
const selections: string[] = [];
const library = { accounts: [global, full], select: (id: string) => selections.push(id) };
const wanted = { current: { ...legacy, mapId: 1, replayId: recent.replayId } };
const selected = (value: { key: string }) => selections.push(value.key);
arrive(library, wanted, accountKey(global), global.snapshot.matches, selected);
arrive(library, wanted, accountKey(full), full.snapshot.matches, selected);
arrive(library, wanted, accountKey(global), global.snapshot.matches, selected);
assert.deepEqual(selections, [accountKey(full), recent.replayId], 'skip international, open once, respect later user selection');
const midnight = new Date(2026, 8, 2).getTime();
const split = byDay([noon, midnight, midnight - 1, new Date(2026, 7, 1).getTime(), new Date(2025, 7, 1).getTime()]
  .map(time => ({ ...recent, time })), true);
assert.deepEqual(Array.from(split.values(), (group: unknown) => (group as PlayedMatch[]).length), [2, 1, 1, 1]);

// Thirty focus changes should only regroup the day headings once. Keep the
// two-column continuation, page changes, locale and local midnight observable.
const body = source.slice(source.indexOf('  // 结果对不上'), source.indexOf('  const list = useListTop'));
let labels = 0, at = '', slot = 0, wide = true, today = Date.UTC(2026, 8, 2, 12), keys = 0;
const slots: { deps: unknown[]; value: unknown }[] = [];
function useMemo(compute: () => unknown, deps: unknown[]) {
  const index = slot++;
  if (!slots[index] || deps.some((d, i) => d !== slots[index].deps[i])) slots[index] = { deps, value: compute() };
  return slots[index].value;
}
const context = {
  Date: new Proxy(Date, { construct: (ctor, args) => Reflect.construct(ctor, args.length ? args : [today]) }),
  records: thousand, issues: new Map<PlayedMatch, string>(), matchKey: (m: PlayedMatch) => { keys++; return String(m.index); },
  platform: 'STEAM_CN', matchReplayPath: (platform: string, id: string) => platform + '/' + id,
  here: { page: 0, filter: 'all', mode: 'all', hero: 'all' }, zh: true, gameCatalog: { modes }, matchResult,
  useMemo, useCallback: (fn: unknown, deps: unknown[]) => useMemo(() => fn, deps),
  useRef: () => ({}), useState: () => [at], useSyncExternalStore: () => wide, onWide() {},
  dayWords() { labels++; return 'day'; }, counted: String, PAGE_SIZE: 30, matchMillis,
};
const render = runInNewContext(stripTypeScriptTypes(helpers + '\n() => {\n' + body +
  '\nreturn { columns, stop, total, visible, pageRows }; }'), context);
function draw() { slot = 0; return render(); }
const firstPage = draw().pageRows;
for (let i = 0; i < 30; i++) {
  at = String(i);
  const view = draw();
  assert.equal(view.stop, thousand[i]);
  assert.equal(view.pageRows, firstPage);
  assert.equal(view.pageRows.get(thousand[i]).matchKey, at);
  assert.equal(view.columns[1][0].label, '接左栏');
}
assert.equal(labels, 3, 'one title per day in the full list and each column, even after focus changes');
assert.equal(keys, 30, 'serialize exactly one key per row for all focus changes');
context.platform = 'TAPTAP';
assert.equal(draw().pageRows.get(thousand[0]).replay, 'TAPTAP/' + recent.replayId);
assert.equal(keys, 60);
context.here.page = 1;
assert.equal(draw().stop, thousand[30]);
assert.equal(labels, 5, 'a page turn retains whole-day grouping');
context.zh = false;
assert.equal(draw().columns[1][0].label, 'continued');
assert.equal(labels, 8);
today += 86_400_000;
draw();
assert.equal(labels, 11);
wide = false;
assert.equal(draw().columns[1].length, 0);
context.here.filter = 'win';
context.issues = new Map([[thousand[0], 'pending']]);
assert.equal(draw().visible.length, 999);
context.here.page = 0;
context.here.filter = 'all';
const disputed = draw().pageRows.get(thousand[0]);
assert.equal(disputed.unsure, true);
assert.equal(disputed.result.outcome, 'unknown');
context.here.hero = '8';
assert.equal(draw().visible.length, 0);

// A replay correction may now place the home match on the last page. Do
// not consume its focus target in the render that first schedules the dialog.
const last = { ...thousand[999], replayId: prior.replayId };
const records = [...thousand.slice(0, -1), last];
const target = { current: { ...legacy, replayId: prior.replayId } };
let page = -1, focused = 0;
type TestSelection = { key: string; match: PlayedMatch; focus?: boolean };
const detail = {
  records, visible: records, pageRows: new Map(), selection: null as TestSelection | null,
  phase: 'ready', movedTo: { current: null }, CSS: { escape: String },
  list: { current: { querySelector: () => ({ focus() { focused++; } }) } },
  matchKey: (m: PlayedMatch) => { keys++; return m.replayId + '-' + m.rank; },
  setSelection: (v: TestSelection | null) => { detail.selection = v; },
  useEffect: (fn: () => void) => fn(), useMemo, useCallback: context.useCallback, matchMillis,
};
const logic = source.slice(source.indexOf('  const selected = useMemo('), source.indexOf('  const modeIds ='));
const dialog = runInNewContext(stripTypeScriptTypes(helpers + '\n() => {\n' + logic + '\nreturn selected; }'), detail);
function show() { slot = 0; return dialog(); }
slots.length = 0;
show();
arrive(library, target, accountKey(full), records, (v: TestSelection) => {
  detail.selection = { ...v, key: detail.matchKey(last) };
}, (v: { page: number }) => { page = v.page; });
assert.equal(page, 33);
assert.equal(show(), last);
assert.equal(focused, 0);
keys = 0;
for (let i = 0; i < 20; i++) assert.equal(show(), last);
assert.equal(keys, 0, 'rerendering the dialog does not serialize all 1,000 matches');
detail.selection = null;
show();
assert.equal(focused, 1);
detail.selection = { key: detail.matchKey(last), match: last };
detail.records = records.map(m => ({ ...m }));
assert.equal(show(), detail.records[999], 'sync can replace objects without changing the match');
detail.records = [...records.slice(0, -1), { ...last, rank: 2 }];
assert.equal(show(), undefined);
assert.equal(detail.selection, null, 'a correction that closes the dialog must release automatic selection');
console.log('PASS history chronology, statistics, home selection, focus and day counts');
