import assert from 'node:assert/strict';
import { mock } from 'node:test';
import { readStats, statsQuery } from '../pages/workshop-atelier/statsRequests.ts';

const filters = { slot: 'all', mode: 'coop', difficulty: 'all', days: 7, arenaId: 0, month: '' };
const a = statsQuery(filters);
for (const change of [{ slot: '0' }, { mode: 'pvp' }, { difficulty: 'hard' }, { days: 30 }, { month: '2026-10' }, { arenaId: 2 }, { mutator: 60203 }]) {
  assert.notEqual(statsQuery({ ...filters, ...change }), a, '换了条件，不能用原来的那一份');
}
assert.equal(statsQuery({ ...filters, mutator: 0 }), a, 'mutator=0 不写入 query，保持旧接口缓存键一致');
assert.ok(statsQuery({ ...filters, difficulty: 'extreme', arenaId: 82012, mutator: 60203 }).includes('mutator=60203'));

let requests = 0;
const payload = {
  cacheTtlSeconds: 30, overview: { modeBreakdown: { coop: 10, pvp: 0, other: 0 }, slotTotals: [] },
  heroes: [], maps: [], chips: [], synergies: [], dailyTrend: [],
};
const ok = (id: number) => Response.json({ ...payload, overview: { ...payload.overview, id } });
const read = (key = a, force = false, fetch: typeof globalThis.fetch = async () => ok(++requests)) =>
  readStats(key, new AbortController().signal, force, fetch);
const tick = () => new Promise<void>(resolve => setImmediate(resolve));
mock.timers.enable({ apis: ['Date', 'setTimeout'], now: 100000 });
try {
  const shared = await Promise.all([read(), read(), read()]);
  assert.equal(requests, 1);
  assert.equal(shared[0], shared[1]);
  await read();
  assert.equal(requests, 1);
  mock.timers.tick(30_001);
  await read();
  assert.equal(requests, 2);
  const old = Promise.withResolvers<Response>();
  const abandoned = new AbortController();
  let wire: AbortSignal | undefined;
  const late = readStats(a, abandoned.signal, true, async (_url, init) => {
    wire = init?.signal ?? undefined;
    return old.promise;
  });
  const checkAbort = assert.rejects(late, { name: 'AbortError' });
  await tick();
  abandoned.abort();
  await checkAbort;
  assert.ok(wire?.aborted);
  await assert.rejects(read('B', false, async () => new Response(null, { status: 503 })), /503/);
  const current = await read(a, true);
  old.resolve(ok(-1));
  await tick();
  assert.equal(await read(), current, 'abandoned response cannot overwrite a newer A');
  const timeout = assert.rejects(read('timeout', false, () => new Promise(() => {})), /超时/);
  await tick();
  mock.timers.tick(12_001);
  await timeout;
  await assert.rejects(read('invalid', false, async () => Response.json({})), /不完整/);
  mock.timers.tick(60_001);
  const wireKey = '/api/stats/matches?' + a;
  const from = (changes: object) => read(wireKey, false, async () => Response.json({ ...payload, ...changes }));
  await assert.rejects(from({ overview: {} }), /不完整/);
  await assert.rejects(from({ heroes: [{ name: 'hero' }] }), /不完整/);
  await assert.rejects(from({ dailyTrend: [null] }), /不完整/);
  for (const mismatch of [{ slot: '0' }, { difficulty: 'hard' }, { mode: 'pvp' }, { month: '2026-02' }, { days: 30 }, { arenaId: 1 }, { mutator: 60201 }]) {
    await assert.rejects(from({ filters: mismatch }), /筛选不符/);
  }
  assert.ok(await from({ filters }), 'invalid replies are not cached');
  const mutatorKey = '/api/stats/matches?' + statsQuery({ ...filters, difficulty: 'extreme', arenaId: 82012, mutator: 60203 });
  assert.ok(await read(mutatorKey, false, async () => Response.json({
    ...payload,
    overview: { ...payload.overview, mutatorSampleMatches: 10, mapDifficultyVariants: [{ mapDifficultyId: 8201201, matches: 5 }] },
    mutators: [{ mutatorId: 60203, matches: 4, topHeroes: [{ heroId: 127, name: '邦妮', picks: 2, winRate: 80 }] }],
    filters: { slot: 'all', mode: 'coop', difficulty: 'extreme', days: 7, arenaId: 82012, mutator: 60203 },
  })), 'mutator payload validates cleanly');
  await assert.rejects(read(mutatorKey, true, async () => Response.json({
    ...payload,
    filters: { slot: 'all', mode: 'coop', difficulty: 'extreme', days: 7, arenaId: 82012, mutator: 60201 },
  })), /筛选不符/);
  await assert.rejects(read(mutatorKey, true, async () => Response.json({
    ...payload,
    mutators: [null],
  })), /不完整/);
  const monthQuery = statsQuery({ ...filters, month: '2026-02' });
  assert.ok(await read(monthQuery, false, async () => Response.json({
    ...payload, filters: { month: '2026-02', days: 28 },
  })), 'a calendar month takes precedence over day count');
  await assert.rejects(read('busy', false, async () => new Response(null,
    { status: 503, headers: { 'Retry-After': '37' } })), /37 秒/);
  await assert.rejects(read('busy'), /受限/);
  mock.timers.tick(60_001);
  const oldest = await read('cache-0');
  for (let i = 1; i <= 8; i++) await read('cache-' + i);
  assert.notEqual(await read('cache-0'), oldest);
  await assert.rejects(read('slow', false, async () => new Response(null,
    { status: 429, headers: { 'Retry-After': '45' } })), /45 秒/);
  const previous = requests;
  await assert.rejects(read('blocked'), /受限/);
  assert.equal(previous, requests);
  mock.timers.tick(45_001);
  await read('blocked');
  assert.equal(requests, previous + 1);
} finally { mock.timers.reset(); }
console.log('PASS filter-bound exports, cancellation, timeout, cache limits, Retry-After');
