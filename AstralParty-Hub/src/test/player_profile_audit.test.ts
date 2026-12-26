import assert from 'node:assert/strict';
import { cachedProfileHistory, loadProfileHistory, reserveRefresh } from '../shared/profileHistoryLoader.ts';
import { profileRequests } from '../shared/profileRequests.ts';
import { fetchPublicPlayer, refreshWebCloudState, syncWebCloudLibrary } from '../shared/webCloudClient.ts';

// This suite uses a fake clock and mocked Tauri/HTTP responses only.
const originalNow = Date.now;
let now = Date.UTC(2026, 8, 18, 12);
Date.now = () => now;
const fiveMinutes = 300_000;
const signal = new AbortController().signal;
const binding = { platform: 'STEAM_CN', gameUid: '45678', verified: true };
const uid = binding.gameUid;
const match = (time: number) => ({
  time, rank: 1, heroId: 102, mapId: 1, index: 0, replayId: '', version: '1',
});
const old = Array.from({ length: 1000 }, (_, i) => match(now - (1440 + i) * 60_000));
function cloud(rows: typeof old) {
  return {
    identity: { uid },
    account: {
      platform: 'PHONE_CN', role: 'MAIN', observedAt: new Date(now).toISOString(),
      snapshot: { playerId: 45678, name: 'cloud', level: 7, exp: 0, heroes: [], skins: [], altArts: [], matches: rows },
    },
  };
}

let signedIn = true;
let snapshot = cloud(old);
const calls: string[] = [];
Object.defineProperty(globalThis, 'localStorage', {
  value: { getItem: (key: string) => key === 'xingshu.web.cloudToken' && signedIn ? 'mock' : null },
});
globalThis.fetch = async (url, init) => {
  calls.push(String(url));
  if (url === '/auth/me') return Response.json({ account: { uid } });
  if (url === '/account/data') return Response.json(snapshot);
  if (url === '/account/data/sync') return Response.json({ sync: { status: 'ready' } });
  if (url === '/api/player/public') {
    return Response.json({ player: { uid: JSON.parse(String(init?.body)).uid, nick: 'public', matches: [match(now - 1000)] } });
  }
  throw new Error('unexpected network request');
};

// Releasing a UI subscription cannot stop an IPC already running in Rust.
let nativeCalls = 0;
let respond!: (result: ReturnType<typeof cloud>) => void;
const held = {
  async page() { return null; },
  async cloud() {
    nativeCalls++;
    return new Promise<ReturnType<typeof cloud>>(resolve => { respond = resolve; });
  },
};
const tick = () => new Promise(resolve => setImmediate(resolve));
for (let i = 0; i < 6; i++) {
  const view = new AbortController();
  const reading = loadProfileHistory(binding, 'desktop', view.signal, false, held);
  await tick();
  view.abort();
  await assert.rejects(reading, { name: 'AbortError' });
}
const lastView = loadProfileHistory(binding, 'desktop', signal, false, held);
await tick();
assert.equal(nativeCalls, 1);
respond(cloud(old));
assert.equal((await lastView).history?.records.length, 1000);
assert.deepEqual(calls, []);

now += fiveMinutes;
const local = {
  ...held,
  async page() {
    return {
      playerId: uid, platform: 'STEAM_CN', name: 'local', level: 8, observedAt: new Date(now).toISOString(),
      matches: [match(now - 1000), old[0]], next: null,
    };
  },
};
const combined = await loadProfileHistory(binding, 'desktop', signal, false, local);
assert.ok(combined.history);
assert.equal(combined.history.records.length, 1001);
assert.equal(combined.history.source, 'combined');
assert.equal(nativeCalls, 1);
profileRequests.clearPrivate('local-sync');
assert.equal((await loadProfileHistory(binding, 'desktop', signal, false, local)).history?.records.length, 1001);
assert.equal(nativeCalls, 1, 'a successful local sync does not require another download');
profileRequests.clearPrivate();
assert.equal(cachedProfileHistory('desktop', binding), undefined);
assert.equal((await loadProfileHistory(binding, 'desktop', signal, false, local)).history?.records.length, 2);

// Old invocations finishing after logout cannot re-populate the private cache.
const pending = loadProfileHistory(binding, 'before-logout', signal, false, held);
await tick();
profileRequests.clearPrivate();
respond(cloud(old));
await assert.rejects(pending, { name: 'AbortError' });
assert.equal(cachedProfileHistory('before-logout', binding), undefined);

const retryAt = now + 78_000;
const limited = await loadProfileHistory(binding, 'limited', signal, false, {
  ...held,
  async cloud() { throw { code: 'PROFILE_RATE_LIMIT', context: { status: 429, retryAt } }; },
});
assert.equal(limited.failure, 'limit');
assert.equal(profileRequests.retryTime('public'), retryAt);
assert.ok(!reserveRefresh('limited', binding));
await assert.rejects(fetchPublicPlayer('654321'), /429/);
assert.deepEqual(calls, [], 'no public request after a native 429');
now = retryAt;
assert.ok(reserveRefresh('limited', binding));

// A snapshot used for the first time at 4:59 must expire one second later.
snapshot = cloud(old);
await refreshWebCloudState();
const expires = now + fiveMinutes;
now = expires - 1000;
const web = await loadProfileHistory(binding, 'web', signal, false);
assert.equal(web.history?.records.length, 1000);
assert.equal(cachedProfileHistory('web', binding)?.expires, expires);
assert.deepEqual(calls.splice(0), ['/auth/me', '/account/data']);
now = expires;
snapshot = cloud([match(now - 1000), ...old]);
assert.equal((await loadProfileHistory(binding, 'web', signal, false)).history?.records.length, 1001);
assert.deepEqual(calls.splice(0), ['/auth/me', '/account/data']);
now += 1000;
snapshot = cloud([match(now), ...snapshot.account.snapshot.matches]);
await syncWebCloudLibrary();
assert.equal((await loadProfileHistory(binding, 'web', signal, false)).history?.records.length, 1002);
assert.deepEqual(calls.splice(0), ['/account/data/sync', '/auth/me', '/account/data']);

// Five ordinary/manual loads with older cloud games use 15 wire requests
// when logged in and only 5 when the cloud account is absent.
for (const login of [true, false]) {
  signedIn = login;
  now += 600_000;
  profileRequests.clearPrivate();
  for (let i = 0; i < 5; i++) {
    if (i) {
      now += i === 1 ? 1000 : 15_000;
      assert.ok(reserveRefresh('quota', binding));
    }
    await loadProfileHistory(binding, 'quota', signal, i > 0);
  }
  assert.equal(calls.length, login ? 15 : 5);
  for (let i = 0; i < (login ? 5 : 15); i++) await fetchPublicPlayer(String(60000 + (login ? 100 : 0) + i));
  assert.equal(calls.length, 20);
  await assert.rejects(fetchPublicPlayer('99999'), /429/);
  assert.equal(calls.splice(0).length, 20, 'the 21st request is stopped before fetch');
}
Date.now = originalNow;
console.log('PASS profile audit: native remount, backoff, logout, retained games, expiry, sync and HTTP accounting');
