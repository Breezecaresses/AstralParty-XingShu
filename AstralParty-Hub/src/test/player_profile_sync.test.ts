import assert from 'node:assert/strict';
import { profileRequests, ProfileRateLimit } from '../shared/profileRequests.ts';
import { readNativeLibrary } from '../shared/profileLibrary.ts';
import { loadProfileHistory } from '../shared/profileHistoryLoader.ts';
import {
  fetchPublicPlayer, getWebCloudSnapshot, logoutWebCloud, pollWebCloudLogin,
  startWebCloudLogin, syncWebCloudLibrary,
} from '../shared/webCloudClient.ts';

const originalNow = Date.now;
let now = Date.UTC(2026, 8, 18, 12);
Date.now = () => now;
const tokenKey = 'xingshu.web.cloudToken';
const values = new Map<string, string>();
Object.defineProperty(globalThis, 'localStorage', { value: {
  getItem: (key: string) => values.get(key) ?? null,
  setItem: (key: string, value: string) => values.set(key, value),
  removeItem: (key: string) => values.delete(key),
} });
Object.defineProperty(globalThis, 'window', { value: {
  setTimeout(callback: () => void, delay: number) { now += delay; queueMicrotask(callback); },
} });
const tick = () => new Promise(resolve => setImmediate(resolve));
const uid = '45678';
const binding = { platform: 'STEAM_CN', gameUid: uid, verified: true };
const controller = new AbortController();
const rows = Array.from({ length: 1000 }, (_, i) => ({
  time: now - 60_000 * (i + 1), heroId: 102, mapId: 1, rank: 1,
  index: i, replayId: String(1000000000000000 + i), version: '1',
}));
const library = (matches: unknown) => ({
  identity: { uid, nick: 'test' },
  account: {
    platform: 'PHONE_CN', observedAt: new Date(now).toISOString(),
    snapshot: { playerId: Number(uid), name: 'test', level: 7, matches },
  },
});
const read = (force = false) => loadProfileHistory(binding, 'web', controller.signal, force);

// A delayed network response may ignore cancellation. It still cannot commit.
let finish!: (response: Response) => void;
globalThis.fetch = async path => {
  if (path === '/auth/device') return Response.json({
    request_id: 'test-grant', login_url: 'https://124.221.176.134/login#test-grant.abcdefghijklmnop',
    qr_png: 'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/lOUAAAAASUVORK5CYII=',
  });
  if (path === '/auth/device/poll') return new Promise<Response>(resolve => { finish = resolve; });
  if (path === '/auth/logout') return Response.json({});
  throw Error('unexpected auth request');
};
for (const mode of ['close', 'new', 'logout']) {
  const close = new AbortController();
  const old = await startWebCloudLogin(close.signal);
  const poll = pollWebCloudLogin(old, close.signal);
  if (mode === 'close') close.abort();
  if (mode === 'new') await startWebCloudLogin();
  if (mode === 'logout') {
    values.set(tokenKey, 'subsequent-login');
    await logoutWebCloud();
  }
  finish(Response.json({ status: 'succeeded', access_token: 'stale' }));
  assert.equal((await poll).status, 'superseded');
  assert.equal(values.has(tokenKey), false);
  assert.equal(getWebCloudSnapshot().account, null);
}

const calls: string[] = [];
values.set(tokenKey, 'test');
let response: unknown = library(rows.slice(50));
globalThis.fetch = async path => {
  calls.push(String(path));
  if (path === '/auth/me') return Response.json({ account: { uid } });
  if (path === '/account/data') return Response.json(response);
  if (path === '/api/player/public') return Response.json({ player: { uid, matches: rows.slice(50, 52) } });
  throw Error('unexpected profile request');
};
assert.equal((await read()).history?.records.length, 950);
response = library([{}, rows[0], null, { ...rows[2], time: 'invalid' }]);
const mixed = await read(true);
assert.equal(mixed.history?.records.length, 951);
assert.ok(mixed.partial);
response = library([{}]);
const bad = await read(true);
assert.equal(bad.history?.records.length, 951);
assert.ok(bad.partial);
now += 600_000;
calls.length = 0;

// The final polling response already carries the library. Do not fetch it
// twice, even if another view is waiting for the same sync.
let polls = 0;
globalThis.fetch = async path => {
  calls.push(String(path));
  if (path === '/account/data/sync') return Response.json({ sync: { status: 'running' } });
  if (path === '/account/data' && !polls++) return Response.json({ ...library(rows), sync: { status: 'ready' } });
  return new Response('', { status: 429 });
};
const done = await Promise.all([syncWebCloudLibrary(), syncWebCloudLibrary()]);
assert.ok(done.every(result => result.status === 'ready'));
assert.equal(getWebCloudSnapshot().libraryAccount?.snapshot.matches?.length, 1000);
assert.equal((await read()).history?.records.length, 1000);
assert.deepEqual(calls.splice(0), ['/account/data/sync', '/account/data']);

// Progress observations and public lookups share the two-request queue.
const release: Array<() => void> = [];
let running = 0, peak = 0;
globalThis.fetch = async (path, init) => {
  if (path === '/account/data/sync') return Response.json({ sync: { status: 'running' } });
  peak = Math.max(peak, ++running);
  await new Promise<void>(resolve => { release.push(resolve); });
  running--;
  if (path === '/account/data') return Response.json({ sync: { status: 'error' } });
  assert.equal(path, '/api/player/public');
  return Response.json({ player: { uid: JSON.parse(String(init?.body)).uid, matches: [] } });
};
const sync = syncWebCloudLibrary();
await tick();
const jobs = [sync, fetchPublicPlayer('12345'), fetchPublicPlayer('98765')];
await tick();
assert.equal(running, 2);
while (release.length) { release.shift()!(); await tick(); }
await Promise.all(jobs);
assert.equal(peak, 2);

// Status-only servers still require the authenticated follow-up. A failed
// read must not produce a success banner or a second retry during cooldown.
globalThis.fetch = async path => {
  calls.push(String(path));
  if (path === '/account/data/sync') return Response.json({ sync: { status: 'ready' } });
  if (path === '/auth/me') return Response.json({ account: { uid } });
  return new Response('', { status: 429, headers: { 'Retry-After': '60' } });
};
await assert.rejects(syncWebCloudLibrary(), ProfileRateLimit);
await assert.rejects(syncWebCloudLibrary(), ProfileRateLimit);
assert.deepEqual(calls.splice(0), ['/account/data/sync', '/auth/me', '/account/data']);
now += 600_000;
profileRequests.clearPrivate();

// The launcher library and the profile consume the same validated raw data.
let invokes = 0;
const cloud = async () => { invokes++; return JSON.parse(JSON.stringify(library(rows))); };
const native = { async page() { return null; }, cloud };
await loadProfileHistory(binding, 'desktop', controller.signal, false, native);
for (let i = 0; i < 12; i++) {
  now += 5000;
  assert.equal((await readNativeLibrary(cloud)).account?.snapshot.matches?.length, 1000);
}
assert.equal(invokes, 1);
await assert.rejects(readNativeLibrary(async () => JSON.parse(JSON.stringify(library({}))), undefined, true),
  /PROFILE_INVALID_MATCHES/);
await assert.rejects(readNativeLibrary(async () => ({ ...await cloud(), identity: { uid: '98765' } }), undefined, true),
  /PROFILE_ID_MISMATCH/);
assert.equal(profileRequests.cloudOwner, null);
Date.now = originalNow;
console.log('PASS profile grant cancellation, row validation, sync session, concurrency and shared desktop cache');
