import assert from 'node:assert/strict';
import { mock } from 'node:test';
import { readView, wireOf } from '../xs/web/stats/address.ts';
import { keptStats, preloadStats, statsKey, watchStats } from '../xs/web/stats/prefetch.ts';
import type { Trouble } from '../xs/web/stats/trouble.ts';

const body = (name: string, extra = {}) => Response.json({
  generatedAt: name, cacheTtlSeconds: 0, overview: { modeBreakdown: {}, slotTotals: [] },
  heroes: [], maps: [], chips: [], synergies: [], dailyTrend: [], ...extra,
});
const requests: Array<{ url: string; signal: AbortSignal; cache?: RequestCache }> = [];
const original = globalThis.fetch;
let reply = async () => body('first');
const tick = async (ms = 0) => {
  mock.timers.tick(ms);
  await new Promise<void>((done) => setImmediate(done));
};
const params = (query: string) => new URLSearchParams(query);
const start = (query: string) => {
  const route = new AbortController();
  preloadStats(params(query), route.signal);
  return route;
};
const show = (query: string, delay = 0, refresh = false) => {
  const wire = wireOf(readView(params(query)));
  const key = statsKey(wire);
  const states: Array<{ busy: boolean; trouble: Trouble | null }> = [];
  const leave = watchStats({ key, wire, refresh, delay }, (busy, trouble) => states.push({ busy, trouble }));
  return { leave, states, read: () => keptStats(key) };
};

mock.timers.enable({ apis: ['Date', 'setTimeout'], now: 1_000_000 });
try {
  globalThis.fetch = async (input, init) => {
    assert.ok(init?.signal);
    requests.push({ url: String(input), signal: init.signal, cache: init.cache });
    return reply();
  };

  const cancelled = new AbortController();
  cancelled.abort();
  preloadStats(params('days=7'), cancelled.signal);
  start('days=7').abort();
  await tick();
  assert.equal(requests.length, 0);

  // The route has already finished fetching when the page arrives. Even a server TTL of zero
  // must not cause another request for the same navigation. Only public filters reach the API.
  const link = 'tab=maps&month=2026-02&map=3&slot=back&mode=pvp&days=7&uid=123';
  start(link);
  await tick();
  assert.equal(requests.length, 1);
  assert.equal(requests[0].url, '/api/stats/matches?slot=all&mode=all&difficulty=all&month=2026-02');
  const landed = Date.now();
  await tick(1_500);
  const maps = show('tab=meta&month=2026-02');
  await tick();
  assert.equal(maps.read()?.at, landed);
  assert.equal(maps.read()?.stats.generatedAt, 'first');
  assert.equal(requests.length, 1);
  assert.deepEqual(maps.states.at(-1), { busy: false, trouble: null });
  start('days=30'); // An import that finished after the view mounted must do nothing.
  await tick();
  assert.equal(requests.length, 1);
  maps.leave();

  await tick(118_499);
  start(link);
  const fresh = show(link);
  await tick();
  assert.equal(requests.length, 1);
  assert.deepEqual(fresh.states, [{ busy: false, trouble: null }]);
  fresh.leave();
  await tick(1);
  reply = async () => body('new');
  start(link);
  await tick();
  const expired = show(link);
  await tick();
  assert.equal(requests.length, 2);
  assert.equal(expired.read()?.stats.generatedAt, 'new');
  expired.leave();

  // One request survives an immediate remount. After handoff the page owns cancellation.
  const slow = Promise.withResolvers<Response>();
  reply = () => slow.promise;
  const route = start('mode=pvp');
  await tick();
  start('mode=pvp&sort=winRate');
  route.abort();
  show('mode=pvp').leave();
  const old = show('mode=pvp');
  await tick();
  assert.equal(requests.length, 3);
  assert.equal(requests[2].signal.aborted, false);
  old.leave();
  await tick();
  assert.equal(requests[2].signal.aborted, true);
  const skipped = show('days=7', 400);
  await tick(399);
  skipped.leave();
  reply = async () => body('chosen');
  const chosen = show('days=30', 400);
  await tick(399);
  assert.equal(requests.length, 3);
  await tick(1);
  slow.resolve(body('too late'));
  await tick();
  assert.equal(requests.length, 4);
  assert.equal(chosen.read()?.stats.generatedAt, 'chosen');
  assert.equal(old.read(), undefined);
  assert.equal(old.states.length, 1);
  chosen.leave();

  reply = () => new Promise<Response>(() => {});
  const away = start('days=90');
  await tick();
  away.abort();
  await tick();
  assert.equal(requests.at(-1)?.signal.aborted, true);
  start('days=90');
  await tick();
  show('days=90').leave(); // unmounted before the zero-delay timer fired
  await tick();
  assert.equal(requests.at(-1)?.signal.aborted, true);

  const prior = requests.length;
  reply = async () => body('wrong', { filters: { mode: 'pvp' } });
  start('mode=coop');
  await tick();
  const failed = show('mode=coop');
  await tick();
  assert.equal(requests.length, prior + 1);
  assert.equal(failed.read(), undefined);
  assert.equal(failed.states.at(-1)?.trouble?.kind, 'failed');
  failed.leave();
  reply = async () => body('retry');
  const retry = show('mode=coop', 0, true);
  await tick();
  assert.equal(requests.at(-1)?.cache, 'no-cache');
  assert.equal(retry.read()?.stats.generatedAt, 'retry');
  retry.leave();

  reply = async () => new Response(null, { status: 429, headers: { 'Retry-After': '37' } });
  const until = Date.now() + 37_000;
  start('map=2');
  await tick();
  const count = requests.length;
  await tick(7_000);
  const limited = show('map=2');
  await tick();
  assert.equal(requests.length, count);
  assert.deepEqual(limited.states.at(-1)?.trouble, { kind: 'limit', until });
  limited.leave();
  const blocked = show('map=3', 0, true);
  await tick();
  assert.equal(requests.length, count);
  assert.deepEqual(blocked.states.at(-1)?.trouble, { kind: 'limit', until });
  blocked.leave();
  await tick(30_000);
  reply = async () => body('ok');
  const again = show('map=2', 0, true);
  await tick();
  assert.equal(requests.length, count + 1);
  assert.equal(again.read()?.stats.generatedAt, 'ok');
  again.leave();

  // The page can see a different filter at mount, for instance on a month boundary.
  reply = () => new Promise<Response>(() => {});
  start('month=2026-01');
  await tick();
  const january = requests.at(-1)!;
  reply = async () => body('february');
  const february = show('month=2026-02&map=1');
  await tick();
  assert.equal(january.signal.aborted, true);
  assert.equal(february.read()?.stats.generatedAt, 'february');
  february.leave();

  // The tab was suspended while code was loading. A response older than the view TTL
  // cannot be promoted to fresh by mounting late.
  start('map=17');
  await tick();
  await tick(120_000);
  reply = async () => body('awake');
  const resumed = show('map=17');
  await tick();
  assert.equal(resumed.read()?.stats.generatedAt, 'awake');
  resumed.leave();
  for (let map = 20; map < 28; map++) {
    const page = show('map=' + map);
    await tick();
    assert.ok(page.read());
    page.leave();
  }
  assert.equal(resumed.read(), undefined, 'only eight view snapshots are retained');

  // 下载页面时曾限流，挂载时已经可以重试。没有网络的旧失败也不能永远复用。
  for (const [mode, wait] of [['limited', 15_000], ['offline', 120_000]] as const) {
    const query = mode === 'limited' ? 'map=31' : 'map=32';
    reply = async () => {
      if (mode === 'offline') throw new TypeError('offline');
      return new Response(null, { status: 429, headers: { 'Retry-After': '15' } });
    };
    start(query);
    await tick();
    const before = requests.length;
    await tick(wait);
    reply = async () => body('back');
    const page = show(query);
    await tick();
    assert.equal(requests.length, before + 1, mode);
    assert.equal(page.read()?.stats.generatedAt, 'back');
    page.leave();
  }
} finally {
  globalThis.fetch = original;
  mock.timers.reset();
}
console.log('PASS public stats handoff, filters, expiry, retry, cancellation, debounce, late responses and Retry-After');
