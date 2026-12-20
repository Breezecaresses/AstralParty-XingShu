import assert from 'node:assert/strict';
import { requestReplay } from '../shared/replayRequests.ts';
import { profileRequests } from '../shared/profileRequests.ts';
import { analyzeReplayById, analyzeReplaySummaryById, uploadReplayFile } from '../shared/webCloudClient.ts';

const originalFetch = globalThis.fetch;
const originalNow = Date.now;
let now = Date.UTC(2026, 11, 19, 12);
const minute = 60_000;
const id = '0123456789012345';
const file = new File(['mock'], 'match.rep');
const full = (signal?: AbortSignal) => analyzeReplayById(id, 'cn', signal);
const summary = (signal?: AbortSignal) => analyzeReplaySummaryById(id, 'cn', signal);
const upload = (signal?: AbortSignal) => uploadReplayFile(file, signal);
const requests = [full, summary, upload];

const success = (replayId = id) => Response.json({ report: {
  replayId, server: 'cn',
  meta: { rounds: 1, modeId: 1, mapName: '测试', difficultyName: '', roomMode: '', version: 'test' },
  players: [{ id: 'seat', label: 'P1', nick: '玩家', heroName: '角色', heroId: 101, slot: 1,
    relics: [], missedShopRounds: [] }],
  board: { nodes: [], edges: [], shopNodes: [] }, steps: [], roundTrends: [], roundEconomy: [],
  transfers: [], transferSummary: { opportunities: [] }, chipEvents: [], missions: [], highlights: [],
} });
const calls: { kind: string; signal?: AbortSignal | null }[] = [];
let respond: () => Response | Promise<Response> = success;
const throttled = (until: number) => ({
  retryAt: until, message: new RegExp('回放.*' + Math.ceil((until - now) / 1000) + ' 秒'),
});

try {
  Date.now = () => now;
  globalThis.fetch = async (input, init) => {
    const kind = String(input).endsWith('/api/replay/upload') && init?.body instanceof FormData ? 'upload'
      : String(input).endsWith('/api/replay/analyze') && JSON.parse(String(init?.body)).summaryOnly ? 'summary' : 'full';
    calls.push({ kind, signal: init?.signal });
    return respond();
  };

  for (const analyze of [analyzeReplayById, analyzeReplaySummaryById]) {
    for (const invalid of ['0000', ' 0000000000000000 ', '0'.repeat(64), 'abc', 'a'.repeat(65)]) {
      await assert.rejects(analyze(invalid), /有效的回放编号/);
    }
    await assert.rejects(analyze(id, 'global'), /只支持国服/);
  }
  assert.equal(calls.length, 0, 'invalid placeholders and unsupported servers do not consume network requests');
  const custom = 'Example_-123';
  respond = () => success(custom);
  assert.equal((await analyzeReplayById(' ' + custom)).replayId, custom);
  assert.equal((await analyzeReplaySummaryById(custom + ' ')).replayId, custom);
  assert.deepEqual(calls.map(c => c.kind), ['full', 'summary']);
  calls.length = 0;
  now += minute;
  respond = success;

  const cancelled = new AbortController();
  cancelled.abort();
  await assert.rejects(full(cancelled.signal), { name: 'AbortError' });
  await assert.rejects(summary(cancelled.signal), { name: 'AbortError' });
  await assert.rejects(upload(cancelled.signal), { name: 'AbortError' });
  assert.equal(calls.length, 0, 'pre-cancelled work must not reach fetch');

  // Neither transport nor response.text() cooperates with abort. Both slots must still be reclaimable.
  const first = new AbortController();
  const second = new AbortController();
  const reading = Promise.withResolvers<void>();
  const stalled = new Promise<never>(() => {});
  respond = () => stalled;
  const pending = full(first.signal);
  respond = () => {
    const response = success();
    response.text = () => { reading.resolve(); return stalled; };
    return response;
  };
  const bodyPending = upload(second.signal);
  await reading.promise;
  await assert.rejects(summary(), /正在解析其他回放/);
  assert.deepEqual(calls.map(c => c.kind), ['full', 'upload']);
  respond = success;
  first.abort();
  const replacement = summary();
  await assert.rejects(pending, { name: 'AbortError' });
  assert.equal((await replacement).replayId, id);
  assert.ok(calls[0].signal?.aborted);
  assert.equal(calls[1].signal?.aborted, false, 'a separate upload remains active');
  second.abort();
  await assert.rejects(bodyPending, { name: 'AbortError' });
  assert.ok(calls[1].signal?.aborted);

  // Keep the other slot busy. Switching rows, leaving the page, and immediately
  // reopening an old summary must all work even if fetch ignores cancellation.
  const unrelated = new AbortController();
  respond = () => stalled;
  const held = upload(unrelated.signal);
  const lateSummary = Promise.withResolvers<Response>();
  const old = new AbortController();
  respond = () => lateSummary.promise;
  const oldRequest = summary(old.signal);
  const oldSignal = calls[calls.length - 1].signal;
  old.abort();
  assert.ok(oldSignal?.aborted);
  const next = new AbortController();
  respond = () => stalled;
  const nextRequest = analyzeReplaySummaryById('0123456789012346', 'cn', next.signal);
  const nextCall = calls[calls.length - 1];
  assert.equal(nextCall.kind, 'summary');
  assert.equal(nextCall.signal?.aborted, false);
  next.abort();
  assert.ok(nextCall.signal?.aborted);
  respond = success;
  const fresh = full();
  await assert.rejects(oldRequest, { name: 'AbortError' });
  await assert.rejects(nextRequest, { name: 'AbortError' });
  assert.equal((await fresh).replayId, id);
  assert.equal((await summary()).replayId, id);
  lateSummary.resolve(new Response('stale failure', { status: 500 }));
  unrelated.abort();
  await assert.rejects(held, { name: 'AbortError' });

  let timedSignal: AbortSignal | undefined;
  await assert.rejects(requestReplay(signal => {
    timedSignal = signal;
    return stalled;
  }, undefined, 5), /回放解析超时/);
  assert.ok(timedSignal?.aborted);
  await assert.rejects(requestReplay(() => { throw new Error('immediate failure'); }), /immediate failure/);
  respond = async () => { throw new TypeError('simulated outage'); };
  await assert.rejects(full(), /无法连接星枢云端/);
  respond = () => new Response('', { status: 503 });
  await assert.rejects(upload(), /HTTP 503/);
  respond = success;
  assert.equal((await Promise.all([summary(), full()])).length, 2, 'failure must release both slots');

  // Exercise all three origins. Each server backoff applies to every replay endpoint, not profile reads.
  for (const [start, status, header, delay] of [
    [full, 429, '26', 26_000],
    [upload, 503, 'date', 42_000],
    [summary, 429, null, minute],
    [summary, 503, '999999999', 5 * minute],
    [upload, 429, '1', 15_000],
  ] as const) {
    now += minute;
    const until = now + delay;
    const retry = header === 'date' ? new Date(until).toUTCString() : header;
    respond = () => new Response('busy', { status, headers: retry ? { 'Retry-After': retry } : {} });
    await assert.rejects(start(), throttled(until));
    const sent = calls.length;
    respond = success;
    now = until - 1;
    for (const request of requests) await assert.rejects(request(), throttled(until));
    assert.equal(calls.length, sent, 'backoff must suppress all replay network traffic');
    assert.doesNotThrow(() => profileRequests.reserveHttp());
    now++;
    assert.equal((await full()).replayId, id);
  }

  // An older request may finish last with a shorter Retry-After. It must not lift the newer limit.
  now += minute;
  const late = Promise.withResolvers<Response>();
  const longer = now + 90_000;
  respond = () => late.promise;
  const older = full();
  respond = () => new Response(null, { status: 429, headers: { 'Retry-After': '90' } });
  await assert.rejects(summary(), throttled(longer));
  late.resolve(new Response(null, { status: 503, headers: { 'Retry-After': '15' } }));
  await assert.rejects(older, throttled(longer));
  now += 16_000;
  respond = success;
  await assert.rejects(upload(), throttled(longer));
  now = longer;

  // One rolling budget counts full reports, summary lookups and uploads together.
  now += minute;
  const sent = calls.length;
  const deadline = now + minute;
  for (let i = 0; i < 20; i++) {
    await requests[i % requests.length]();
    now += 1000;
  }
  assert.deepEqual(calls.slice(sent, sent + 3).map(c => c.kind), ['full', 'summary', 'upload']);
  for (const request of requests) await assert.rejects(request(), throttled(deadline));
  assert.equal(calls.length, sent + 20);
  now = deadline;
  await summary();
  await assert.rejects(upload(), throttled(deadline + 1000));
  assert.equal(calls.length, sent + 21, 'only one slot has aged out');
} finally {
  globalThis.fetch = originalFetch;
  Date.now = originalNow;
}

console.log('PASS replay requests: cancellation, timeout, slot release, shared Retry-After and rolling budget');
