import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import { runInNewContext } from 'node:vm';
import { mock } from 'node:test';
import { homeCareer, homeLibraryQuery } from '../shared/cloudLibrary.ts';
import { careerTotals } from '../shared/personalStats.ts';
import { readNativeLibrary, type NativeLibrary } from '../shared/profileLibrary.ts';

// Use the actual hook and cache with synthetic IPC, storage and a visibility clock.
const source = readFileSync(new URL('../xs/launcher/useHomeStats.ts', import.meta.url), 'utf8')
  .replace(/^import .*$/gm, '').replace(/^export /gm, '');
const document = Object.assign(new EventTarget(), { hidden: false });
const visible = (shown: boolean) => {
  document.hidden = !shown;
  document.dispatchEvent(new Event('visibilitychange'));
};
const settle = () => new Promise(resolve => setImmediate(resolve));
const rows = new Map<string, string>();
const careerKey = 'xingshu.home.career.v1';
const hotKey = 'xingshu.data.hotHeroes.v1';
const localStorage = {
  getItem: (key: string) => rows.get(key) ?? null,
  setItem: (key: string, value: string) => rows.set(key, value),
  removeItem: (key: string) => rows.delete(key),
};
rows.set(hotKey, JSON.stringify({ at: 1, data: { heroes: 'oops', matches: 1, days: 7 } }));
let loggedOut = () => {};
let sync = (_change: 'local-sync' | 'sync') => {};
let ownerChanged = () => {};
const profileRequests = {
  privateSession: 1,
  cloudOwner: '42',
  subscribeOwner(fn: () => void) {
    ownerChanged = fn;
    return () => { ownerChanged = () => {}; };
  },
  subscribePrivate(fn: (change: string) => void) {
    loggedOut = () => { this.privateSession++; fn('session'); };
    sync = change => { this.privateSession++; fn(change); };
    return () => { loggedOut = () => {}; sync = () => {}; };
  },
};
const fresh = { identity: { uid: '42' }, account: {
  snapshot: { playerId: 42, name: 'player', matches: [] }, official: { career: { matches: 3, wins: 0 } },
} };
let cloud: unknown = fresh;
let nativeCache = false;
let local: () => Promise<unknown[]> = async () => [];
let cloudCalls = 0, localCalls = 0, stats = 0;
let slot = 0;
const state: unknown[] = [];
let effect = () => () => {};
let cleanup = () => {};
const instant = Date.UTC(2026, 11, 26);
mock.timers.enable({ apis: ['setTimeout', 'Date'], now: instant });
let revisions: unknown[] = [];
const hooks = runInNewContext(stripTypeScriptTypes(source) +
  '\n({ useCareer, warmHotHeroes, hot: () => hotState });', {
  document, localStorage, profileRequests, AbortController, setTimeout, clearTimeout, Date,
  useState: (initial: unknown) => {
    const i = slot++;
    if (!(i in state)) state[i] = typeof initial === 'function' ? initial() : initial;
    return [state[i], (value: unknown) => { state[i] = typeof value === 'function' ? value(state[i]) : value; }];
  },
  useEffect: (run: typeof effect, deps: unknown[]) => { effect = run; revisions = deps; },
  useRef: (initial: unknown) => state[slot++] ??= { current: initial },
  useWindowReturn: () => {}, isTauriRuntime: () => true,
  invoke: (_command: string, args: { query: ReturnType<typeof homeLibraryQuery> }) => {
    assert.equal(args.query.uid, '42');
    assert.equal(args.query.view, 'home');
    assert.ok(args.query.firstOf.includes('STEAM_CN') && args.query.firstOf.includes('TAPTAP'));
    assert.ok(!args.query.firstOf.includes('STEAM_GLOBAL'));
    localCalls++;
    return local();
  },
  readNativeLibrary: async (_invoke: unknown, signal: AbortSignal, refresh = false) => {
    const fetch = async () => { cloudCalls++; return cloud as NativeLibrary; };
    return nativeCache ? readNativeLibrary(fetch, signal, refresh) : fetch();
  },
  homeCareer, homeLibraryQuery, careerTotals,
  webApiBaseUrl: () => '', gameCatalog: { characters: [] },
  fetch: async (_url: string, options: { signal: AbortSignal }) => {
    stats++;
    if (stats === 1) return new Promise((_resolve, reject) =>
      options.signal.addEventListener('abort', () => reject(new Error('timeout'))));
    return Response.json({ heroes: [{ heroId: 1, name: 'A', picks: 10, pickRate: 42 }] });
  },
});
const render = (uid = 42) => { slot = 0; return hooks.useCareer(uid); };
const mount = () => { cleanup(); render(); cleanup = effect(); };
try {
  let finish!: (value: unknown[]) => void;
  local = () => new Promise(resolve => { finish = resolve; });
  mount();
  mount();
  assert.equal(localCalls, 1, 'a route remount shares its pending native read');
  const firstRead = finish;
  profileRequests.privateSession++;
  mount();
  assert.equal(localCalls, 2, 'a sync invalidates pending local work');
  firstRead([]);
  await settle();
  mount();
  assert.equal(localCalls, 2, 'late completion cannot remove the latest read');
  const stalled = finish;
  mock.timers.tick(5000);
  mount();
  assert.equal(localCalls, 3, 'a stalled IPC does not block a later retry');
  stalled([]);
  await settle();
  loggedOut();
  finish([]);
  await settle();
  assert.equal(rows.has(careerKey), false, 'logout invalidates even a completed cloud read awaiting disk');
  assert.equal(render().career, null);
  const before = revisions;
  ownerChanged();
  render();
  assert.notDeepEqual(revisions, before, 'signing in again with the same UID must restart an aborted read');

  for (const change of ['local-sync', 'sync'] as const) {
    mount();
    await settle(); // the cloud result is available, but the history has not arrived
    const previous = revisions;
    sync(change);
    finish([]);
    await settle();
    assert.equal(rows.has(careerKey), false, 'a completed sync invalidates both halves of an older read');
    render();
    assert.notDeepEqual(revisions, previous, 'refresh once when sync completes');
  }

  local = async () => [];
  localCalls = cloudCalls = 0;
  cloud = { identity: { uid: '42' }, sync: { status: 'running' } };
  mount();
  await settle();
  visible(false);
  mock.timers.tick(60_000);
  await settle();
  assert.equal(cloudCalls, 1);
  visible(true);
  await settle();
  for (let i = 0; i < 5; i++) { mock.timers.tick(6000); await settle(); }
  assert.equal(cloudCalls, 7);
  assert.equal(localCalls, 1, 'no repeat history query while waiting for the first career');
  cloud = fresh;
  mock.timers.tick(6000);
  await settle();
  assert.equal(localCalls, 2, 'recheck the latest match when sync finishes');
  assert.equal(render().career.wins, 0);
  assert.equal(render(43).career, null, 'the first render of another UID never shows old data');
  visible(false);
  mount();
  cleanup();
  visible(true);
  await settle();
  assert.equal(localCalls, 2, 'a deferred read is removed on unmount');

  // Returning home after submitting a sync can initially show the previous
  // complete account alongside a still-running sync.
  cloud = { ...fresh, sync: { status: 'running' } };
  cloudCalls = localCalls = 0;
  mount();
  await settle();
  assert.equal(render().career.matches, 3);
  for (let i = 0; i < 3; i++) { mock.timers.tick(6000); await settle(); }
  assert.equal(cloudCalls, 4, 'an old complete career must not stop sync checks');
  assert.equal(localCalls, 1, 'no repeat local merge while the cloud reports old totals');
  assert.equal(render().career.matches, 3);
  cloud = { ...fresh, account: { ...fresh.account, official: { career: { matches: 4, wins: 1 } } } };
  mock.timers.tick(6000);
  await settle();
  assert.equal(localCalls, 2);
  assert.equal(render().career.matches, 4);
  mock.timers.tick(6000);
  await settle();
  assert.equal(cloudCalls, 5, 'ready stops all scheduled progress checks');
  cleanup();

  const withCounts = (career: { matches?: number; wins?: number }) =>
    ({ ...fresh, account: { ...fresh.account, official: { career } } });
  const confirmed = rows.get(careerKey);
  for (const bad of [{ matches: 3 }, { wins: 1 }, { matches: 3, wins: 4 }, { matches: 3, wins: -1 },
    { matches: 3, wins: 1.5 }, { matches: 0 }, { matches: 0, wins: 1 }]) {
    cloud = withCounts(bad);
    mount();
    await settle();
    assert.equal(render().reading, 'failed');
    assert.equal(render().career.matches, 4);
    assert.equal(render().career.wins, 1);
    assert.equal(rows.get(careerKey), confirmed, 'invalid totals cannot replace or clear the last good career');
  }
  cloud = { ...withCounts({ matches: 3 }), sync: { status: 'running' } };
  mount();
  await settle();
  assert.equal(render().reading, 'busy');
  assert.equal(rows.get(careerKey), confirmed);
  cloud = fresh;
  mock.timers.tick(6000);
  await settle();
  assert.equal(render().reading, 'done');
  assert.equal(render().career.matches, 3);
  assert.equal(JSON.parse(rows.get(careerKey)!).career.wins, 0);
  cloud = withCounts({ matches: 0, wins: 0 });
  mount();
  await settle();
  assert.equal(render().reading, 'done');
  assert.equal(render().career, null);
  assert.equal(rows.has(careerKey), false, 'confirmed zero games clears the previous totals');
  cleanup();
  state.length = 0;
  rows.set(careerKey, JSON.stringify({ uid: '42', career: { matches: 3, wins: 4 } }));
  assert.equal(render().career, null, 'invalid cached totals cannot appear on the first render');
  // The shared native cache can hold an otherwise valid account with broken
  // counters for five minutes. Only an explicit retry may bypass that entry.
  nativeCache = true;
  cloudCalls = 0;
  cloud = withCounts({ matches: 3 });
  mount();
  await settle();
  assert.equal(render().reading, 'failed');
  cloud = fresh;
  mount();
  await settle();
  assert.equal(cloudCalls, 1, 'a passive read respects the native cache');
  render().retry();
  profileRequests.privateSession++;
  mount();
  await settle();
  assert.equal(cloudCalls, 1, 'a retry cannot force a new login to refresh');
  render().retry();
  profileRequests.cloudOwner = '43';
  mount();
  await settle();
  assert.equal(cloudCalls, 1, 'a queued retry cannot force another UID to refresh');
  profileRequests.cloudOwner = '42';
  mount();
  await settle();
  render().retry();
  mount();
  await settle();
  assert.equal(cloudCalls, 2, 'retrying broken counters reads fresh data immediately');
  assert.equal(render().reading, 'done');
  assert.equal(render().career.wins, 0);
  render().retry();
  mount();
  await settle();
  assert.equal(cloudCalls, 2, 'successful data restores normal caching');
  nativeCache = false;
  cleanup();

  assert.equal(hooks.hot().hot, null);
  visible(false);
  for (let i = 0; i < 12; i++) hooks.warmHotHeroes();
  assert.equal(stats, 0);
  visible(true);
  assert.equal(stats, 1);
  mock.timers.tick(15_000);
  await settle();
  assert.equal(hooks.hot().loading, false);
  hooks.warmHotHeroes();
  assert.equal(stats, 1, 'no request storm on navigation after a timeout');
  mock.timers.tick(30_000);
  hooks.warmHotHeroes();
  await settle();
  assert.equal(hooks.hot().hot.heroes[0].heroId, 1);
  hooks.warmHotHeroes();
  assert.equal(stats, 2);

  cloud = { ...fresh, identity: { uid: '43' } };
  profileRequests.cloudOwner = '43';
  const saved = rows.get(careerKey);
  mount();
  await settle();
  assert.equal(render().reading, 'failed');
  assert.equal(rows.get(careerKey), saved, 'a mismatched cloud identity cannot clear or replace the cached career');

  const uid = '123456789012345677', other = '123456789012345678';
  assert.equal(Number(uid), Number(other));
  profileRequests.cloudOwner = uid;
  cloud = { ...fresh, identity: { uid }, account: { ...fresh.account,
    snapshot: { ...fresh.account.snapshot, playerId: uid } } };
  const priorCalls = localCalls;
  cleanup();
  render(Number(uid));
  cleanup = effect();
  await settle();
  assert.equal(render(Number(uid)).career?.matches, 3);
  assert.equal(JSON.parse(rows.get(careerKey)!).uid, uid);
  profileRequests.cloudOwner = other;
  assert.equal(render(Number(other)).career, null, 'different large UIDs must not share a rounded cache key');
  assert.equal(localCalls, priorCalls, 'never ask for the wrong numeric local account');
} finally {
  cleanup();
  mock.timers.reset();
}

// Keep the formatter alive as the local day, year and system time zone change.
const words = readFileSync(new URL('../xs/launcher/data/matchWords.tsx', import.meta.url), 'utf8');
const dates = words.slice(words.indexOf('const moment ='), words.indexOf('const ISSUES_EN:')).replace(/^export /gm, '');
let now = Date.UTC(2026, 5, 20, 12), formats = 0;
const { dayWords, whenWords } = runInNewContext(stripTypeScriptTypes(dates) + '\n({ dayWords, whenWords })', {
  Date: new Proxy(Date, { construct: (ctor, args) => Reflect.construct(ctor, args.length ? args : [now]) }),
  Intl: { DateTimeFormat: function (locale: string, options: Intl.DateTimeFormatOptions) {
    formats++;
    return new Intl.DateTimeFormat(locale, options);
  } },
});
const savedZone = process.env.TZ;
try {
  assert.equal(dayWords(now, false), 'Today');
  assert.equal(dayWords(now - 86_400_000, true), '昨天');
  assert.equal(dayWords('2023-07-14T12:00:00', true), '2023 年 7 月 14 日');
  assert.equal(formats, 0, 'Chinese and relative labels need no English formatter');
  for (const zone of ['UTC', 'Asia/Shanghai', 'America/Los_Angeles']) {
    process.env.TZ = zone;
    for (const iso of ['2025-12-31T23:59:59Z', '2026-01-01T04:30:00Z', '2026-03-08T07:30:00Z',
      '2026-11-01T08:30:00Z', '2024-02-29T22:00:00Z']) {
      const date = new Date(iso);
      const expected = date.toLocaleDateString('en-US', { month: 'short', day: 'numeric',
        year: date.getFullYear() === new Date(now).getFullYear() ? undefined : 'numeric' });
      for (const input of [iso, date.getTime(), date.getTime() / 1000]) assert.equal(dayWords(input, false), expected);
    }
  }
  for (const day of ['2026-03-08', '2026-11-01', '2026-12-31']) {
    now = Date.parse(day + 'T23:59:59');
    const noon = day + 'T12:00:00';
    assert.equal(whenWords(noon, false), 'today 12:00');
    now += 1000;
    assert.equal(whenWords(noon, false), 'yesterday 12:00');
    assert.equal(dayWords(noon, true), '昨天');
  }
  now = Date.parse('2027-01-02T12:00:00');
  assert.equal(dayWords('2026-12-31T12:00:00', false), 'Dec 31, 2026');
  assert.equal(dayWords('2026-12-31T12:00:00', true), '2026 年 12 月 31 日');
  for (const bad of ['invalid', NaN, Infinity]) {
    assert.equal(dayWords(bad, false), 'Invalid Date');
    assert.doesNotThrow(() => dayWords(bad, true));
  }
  const nativeCall = mock.method(Date.prototype, 'toLocaleDateString');
  try {
    for (let i = 0; i < 1000; i++) dayWords(instant - i * 900_000, false);
    assert.equal(nativeCall.mock.callCount(), 0, 'no per-record formatter creation for 1000 matches');
    assert.equal(formats, 2, 'one formatter with a year and one without');
  } finally {
    nativeCall.mock.restore();
  }
} finally {
  if (savedZone === undefined) delete process.env.TZ;
  else process.env.TZ = savedZone;
}
console.log('PASS home UID changes, hidden sync, pending logout, hot cache, timeout recovery and local date labels');
