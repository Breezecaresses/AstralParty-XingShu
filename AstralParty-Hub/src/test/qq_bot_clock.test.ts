import assert from 'node:assert/strict';
import { qqClockOffset, qqLocalDeadline, qqNow, observeQqClock, subscribeQqClock } from '../shared/qqBotClock.ts';
import { qqBotGrant } from '../shared/qqBotProtocol.ts';
import { checkMatchList } from '../shared/profileRequests.ts';

const originalNow = Date.now;
let server = Date.UTC(2026, 9, 10, 13, 30, 0, 850);
let local = server - 5000;
Date.now = () => local;
const stamp = () => new Date(server).toUTCString();
let changes = 0;
const stop = subscribeQqClock(() => changes++);
for (const date of [null, '', '12', new Date(server).toISOString(), new Date(server - 700_000).toUTCString()]) {
  observeQqClock(date, local, local);
}
observeQqClock(stamp(), local - 15_001, local);
observeQqClock(stamp(), local + 1, local);
assert.equal(changes, 0);
assert.equal(qqNow(), local);
observeQqClock(stamp(), local - 50, local);
assert.equal(changes, 1);
const adjusted = qqNow();
assert.ok(adjusted >= server && adjusted < server + 1050);
assert.equal(qqLocalDeadline(server + 5000) - local, server + 5000 - adjusted);
// An older, slower in-flight response cannot rewind a newer sample.
observeQqClock(new Date(server - 5000).toUTCString(), local - 100, local);
assert.equal(qqNow(), adjusted);
stop();

const store = new Map([['xingshu.platform.token', 'synthetic']]);
Object.defineProperty(globalThis, 'localStorage', { value: {
  getItem: (key: string) => store.get(key) ?? null,
  setItem: (key: string, value: string) => store.set(key, value),
  removeItem: (key: string) => store.delete(key),
} });
Object.defineProperty(globalThis, 'window', { value: Object.assign(new EventTarget(), { setTimeout }) });
const api = await import('../shared/platformAccountClient.ts');
const qq = await import('../shared/qqBotAccess.ts');
const { loadProfileHistory } = await import('../shared/profileHistoryLoader.ts');
const current = () => api.getPlatformAccountSnapshot().gameBindings[0];
const signal = new AbortController().signal;
const offer = { version: 1, scope: 'profile.read', status: 'unlinked' };
const base = { id: 'bclock', platform: 'STEAM_CN', verified: true, gameUid: '45678' };
const envelope = { bindingId: base.id, platform: base.platform, gameUid: base.gameUid, scope: offer.scope };
let grant: typeof offer & { grantId?: string; expiresAt?: number } = offer;
let profileCalls = 0;
const row = { time: server - 200, mapId: 1, heroId: 12, rank: 1 };
// Do not weaken the existing checks for unrelated cloud responses.
assert.throws(() => checkMatchList([row]));
globalThis.fetch = async path => {
  const response = (json: unknown) => Response.json(json, { headers: { Date: stamp(), 'Cache-Control': 'no-store' } });
  if (path === '/api/platform/me') return response({ user: { id: 'fixture' }, gameBindings: [{ ...base, qqBotAccess: grant }] });
  if (String(path).endsWith('/qq-bot/requests')) return response({ ...envelope, expiresAt: server + 300_000,
    requestId: 'clock-request-1234567', code: 'ABCD234567' });
  if (String(path).endsWith('/qq-bot/profile')) {
    profileCalls++;
    return response({ ...envelope, grantId: grant.grantId, account: {
      platform: base.platform, observedAt: new Date(server - 50).toISOString(),
      snapshot: { playerId: 45678, name: 'fixture', level: 4, matches: [row] },
    } });
  }
  throw new Error('Unexpected request');
};
server += 10_000;
local += 6000;
row.time = server - 200;
await api.refreshPlatformAccount();
assert.ok(qqClockOffset() >= 9000);
assert.equal((await qq.startQqBotLink(current())).expiresAt, server + 300_000);
const until = server + 20_000;
grant = { ...offer, status: 'linked', grantId: 'clock-grant', expiresAt: until };
await api.refreshPlatformAccount();
const result = await loadProfileHistory(current(), 'clock', signal, false);
assert.equal(result.qqStatus, 'active');
assert.equal(result.history?.records[0]?.time, row.time);
assert.equal(result.history?.records[0]?.resultAt, server - 50);
assert.equal(result.partial, false);
let deadline = Infinity;
await qq.readQqBotProfile(current(), signal, false, value => { deadline = value; });
assert.ok(deadline <= local + 20_000 && deadline > local + 18_000);
assert.equal(profileCalls, 1);
server += 20_000;
local += 20_000;
assert.equal(qqBotGrant(current()), undefined);
await assert.rejects(qq.readQqBotProfile(current(), signal));

// A fast device clock must not reject an unexpired short-lived grant.
local = server + 16_000;
grant = { ...grant, grantId: 'clock-grant-two', expiresAt: server + 6000 };
await api.refreshPlatformAccount();
assert.ok(qqClockOffset() < -15_000);
assert.equal(qqBotGrant(current())?.grantId, 'clock-grant-two');
assert.equal(changes, 1);
Date.now = originalNow;
console.log('PASS QQ Bot clock skew, isolated validation and cache expiry');
