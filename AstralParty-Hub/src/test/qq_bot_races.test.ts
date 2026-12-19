import assert from 'node:assert/strict';
import { profileRequests } from '../shared/profileRequests.ts';
import { qqClockOffset, qqLocalDeadline } from '../shared/qqBotClock.ts';
import type { QqBotAccess } from '../shared/qqBotProtocol.ts';

// Isolated process. All storage, timers, login and API responses are synthetic.
const rows = new Map<string, string>();
const changed = 'xingshu.platform.bindingsChanged';
const notifications: string[] = [];
Object.defineProperty(globalThis, 'localStorage', { value: {
  getItem: (key: string) => rows.get(key) ?? null,
  setItem(key: string, value: string) {
    rows.set(key, value);
    if (key === changed) notifications.push(value);
  },
  removeItem: (key: string) => rows.delete(key),
} });
let now = Date.UTC(2026, 8, 1, 12);
Date.now = () => now;
const jobs = new Map<number, { run: () => void; delay: number }>();
let timer = 0;
const events = Object.assign(new EventTarget(), {
  setTimeout(run: () => void, delay: number) {
    jobs.set(++timer, { run, delay });
    return timer;
  },
});
const clear = globalThis.clearTimeout;
globalThis.clearTimeout = ((id: number) => {
  if (!jobs.delete(id)) clear(id);
}) as typeof clearTimeout;
Object.defineProperty(globalThis, 'window', { value: events });
const browser = { onLine: true };
Object.defineProperty(globalThis, 'navigator', { value: browser, configurable: true });
async function wake(delay: number) {
  assert.equal(jobs.size, 1);
  const [id, job] = [...jobs][0];
  assert.equal(job.delay, delay);
  jobs.delete(id);
  now += delay;
  job.run();
  await new Promise(resolve => setImmediate(resolve));
}
const api = await import('../shared/platformAccountClient.ts');
const qq = await import('../shared/qqBotAccess.ts');
const offer = { version: 1, scope: 'profile.read', status: 'unlinked' } as const;
const revoked = { ...offer, status: 'revoked' } as const;
const grant = { ...offer, status: 'linked', grantId: 'mock-grant', expiresAt: now + 3_600_000 } as const;
const game = { id: 'a', platform: 'STEAM_CN', gameUid: '4567', verified: true };
const user = { id: 'A', username: 'test' };
const binding = () => api.getPlatformAccountSnapshot().gameBindings[0];
const withAccess = (qqBotAccess: QqBotAccess) => ({ ...game, qqBotAccess });
let access: QqBotAccess = grant;
let checks = 0;
let me: 'ok' | 'offline' | 'limit' = 'ok';
const sent: string[] = [];
const requestId = 'request-12345678';
const response = { bindingId: game.id, platform: game.platform, gameUid: game.gameUid, scope: offer.scope };
const profile = () => ({ ...response, grantId: grant.grantId, account: {
  platform: game.platform, observedAt: new Date(now - 1000).toISOString(),
  snapshot: { playerId: 4567, name: 'Test', level: 20, matches: [] },
} });
const limited = (status = 429) => new Response(null, { status, headers: { 'Retry-After': '65' } });
let answer: () => Response | Promise<Response> = () => { throw Error('unexpected request'); };
globalThis.fetch = async (path, init) => {
  if (path === '/api/platform/login') return Response.json({ user, token: 'mock-A', gameBindings: [withAccess(access)] });
  if (path === '/api/platform/me') {
    checks++;
    if (me === 'offline') throw Error('offline');
    if (me === 'limit') return limited();
    return Response.json({ user, gameBindings: [withAccess(access)] });
  }
  sent.push((init?.method ?? 'GET') + ' ' + path);
  return answer();
};
await api.loginPlatformAccount({ username: 'test', password: 'synthetic-only' });

// An earlier binding mutation cannot resurrect a grant that /me just withdrew.
let finish!: (response: Response) => void;
answer = () => new Promise(resolve => { finish = resolve; });
const primary = api.setPrimaryPlatformGameBinding(game.id);
access = revoked;
await api.refreshPlatformAccount();
finish(Response.json({ bindings: [withAccess(grant)] }));
await primary;
assert.equal(checks, 2, 'a stale mutation must reconcile with the server');
assert.equal(qq.qqBotAccess(binding())?.status, 'revoked');
assert.throws(() => api.currentQqBinding(withAccess(grant)));

// A synchronous panel cleanup should abort its result, not the tab notification.
const controller = new AbortController();
const stop = api.subscribePlatformAccount(() => {
  if (qq.qqBotGrant(binding())) controller.abort();
});
access = grant;
notifications.length = 0;
await assert.rejects(qq.checkQqBotLink(binding(), controller.signal), { name: 'AbortError' });
stop();
assert.equal(notifications.length, 1);
assert.ok(!notifications[0].includes(grant.grantId));
await api.refreshPlatformAccount();
assert.equal(notifications.length, 1, 'identical checks do not ping-pong between tabs');

// A proxy can lose the response after deletion. Suspend immediately even if
// the server requested a long wait. Bound automatic rechecks and resume online.
answer = () => Response.json(profile());
const linked = binding();
const read = () => qq.readQqBotProfile(linked, new AbortController().signal);
assert.ok(await read());
const before = checks;
access = revoked;
answer = () => limited(503);
await assert.rejects(qq.unlinkQqBot(linked), { status: 503, retryAt: now + 65_000 });
assert.equal(binding().qqUnlinkPending, true);
await assert.rejects(read());
assert.equal(checks, before);
me = 'offline';
await wake(65_000);
await wake(15_000);
await wake(15_000);
assert.equal(checks, before + 3);
assert.equal(jobs.size, 0);
browser.onLine = false;
events.dispatchEvent(new Event('focus'));
await wake(15_000);
assert.equal(checks, before + 3);
browser.onLine = true;
me = 'ok';
events.dispatchEvent(new Event('online'));
await wake(120);
assert.equal(binding().qqUnlinkPending, undefined);
assert.equal(qq.qqBotAccess(binding())?.status, 'revoked');

// Cancellation conflicts are resolved by checking, never deleting a grant.
const cancel = () => qq.cancelQqBotLink(binding(), requestId);
answer = () => new Response(null, { status: 409 });
const beforeConflict = checks;
assert.equal(await cancel(), 'uncertain');
access = grant;
assert.equal(await cancel(), 'linked');
assert.equal(checks, beforeConflict + 2);
assert.equal(qq.qqBotGrant(binding())?.grantId, grant.grantId);
assert.ok(sent.at(-1)?.endsWith('/requests/' + requestId));
access = offer;
await api.refreshPlatformAccount();
for (const status of [404, 410]) {
  answer = () => new Response(null, { status });
  assert.equal(await cancel(), 'expired');
}
answer = () => Response.json({ ok: false });
assert.equal(await cancel(), 'uncertain');
answer = () => Response.json({});
assert.equal(await cancel(), 'cancelled');
const count = sent.length;
await assert.rejects(cancel(), { status: 429 });
assert.equal(sent.length, count, 'a seventh cancellation cannot reach the server');
now += 61_000;
for (const invalid of [new Response(null, { status: 200 }), Response.json([]), Response.json(null),
  new Response('<html>proxy</html>'), Response.json({}, { status: 202 })]) {
  answer = () => invalid;
  assert.equal(await cancel(), 'uncertain');
}

// Neither the query budget nor a different mutation's cooldown blocks revocation.
now += 61_000;
profileRequests.throttle(now + 65_000);
me = 'limit';
await api.refreshPlatformAccount();
answer = () => limited();
await assert.rejects(qq.startQqBotLink(binding()), { status: 429 });
answer = () => new Response(null, { status: 409 });
const blocked = checks;
assert.equal(await cancel(), 'uncertain');
assert.equal(checks, blocked, '/me backoff is respected even after a conflict');
answer = () => new Response(null, { status: 204 });
assert.equal(await cancel(), 'cancelled');
now += 66_000;
me = 'ok';
access = grant;
await api.refreshPlatformAccount();
profileRequests.throttle(now + 65_000);
me = 'limit';
await api.refreshPlatformAccount();
answer = () => limited();
await assert.rejects(qq.unlinkQqBot(binding()), { status: 429 });
assert.ok(qq.qqBotGrant(binding()), 'a definitive 429 did not commit a deletion');
const afterLimit = sent.length;
await assert.rejects(qq.unlinkQqBot(binding()), { status: 429 });
assert.equal(sent.length, afterLimit);
now += 66_000;
profileRequests.throttle(now + 65_000);
answer = () => Response.json({ bindings: [withAccess(revoked)] });
await qq.unlinkQqBot(binding());
assert.equal(qq.qqBotAccess(binding())?.status, 'revoked');

// Only successful uncached platform responses may adjust the grant clock.
now = Math.ceil((now + 66_000) / 1000) * 1000;
const headers = { Date: new Date(now + 120_000).toUTCString() };
const challenge = { ...response, requestId, code: 'ABCD234567', expiresAt: now + 360_000 };
answer = () => new Response(null, { status: 403, headers });
await assert.rejects(qq.startQqBotLink(binding()));
assert.equal(qqClockOffset(), 0);
answer = () => Response.json(challenge, { headers: { ...headers, Age: '2' } });
await assert.rejects(qq.startQqBotLink(binding()));
assert.equal(qqClockOffset(), 0);
answer = () => Response.json(challenge, { headers });
assert.equal((await qq.startQqBotLink(binding())).expiresAt, challenge.expiresAt);
assert.ok(qqClockOffset() >= 120_000);
me = 'ok';
access = { ...grant, expiresAt: now + 180_000 };
await api.refreshPlatformAccount();
answer = () => Response.json(profile(), { headers: { Date: new Date(now + 150_000).toUTCString() } });
let deadline = 0;
await qq.readQqBotProfile(binding(), new AbortController().signal, false, value => { deadline = value; });
assert.equal(deadline, qqLocalDeadline(access.expiresAt));
assert.ok(deadline < now + 30_000);
console.log('PASS QQ Bot mutation races, cancellation, recovery, independent budgets and time correction');
