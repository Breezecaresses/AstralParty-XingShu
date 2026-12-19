import assert from 'node:assert/strict';
import { bindingChannel } from '../shared/platformAccountClient.ts';
import { cachedProfileHistory, loadProfileHistory } from '../shared/profileHistoryLoader.ts';
import { profileRequests, PROFILE_CACHE_MS } from '../shared/profileRequests.ts';
import { getWebCloudIdentity, getWebCloudSnapshot } from '../shared/webCloudClient.ts';

const originalNow = Date.now;
let now = Date.UTC(2026, 8, 18, 12);
Date.now = () => now;
const signal = new AbortController().signal;
const binding = { platform: 'STEAM_CN', gameUid: '45678', verified: true };
const uid = binding.gameUid;
const row = (time: number) => ({ time, rank: 1, heroId: 102, mapId: 1, index: 0, replayId: '', version: '1' });
const rows = Array.from({ length: 1000 }, (_, i) => row(now - (1440 + i) * 60_000));
function library(playerId = uid, platform = 'PHONE_CN') {
  return {
    identity: { uid: playerId },
    account: {
      platform, role: 'MAIN', observedAt: new Date(now).toISOString(),
      snapshot: { playerId: Number(playerId), name: 'cloud', level: 7, exp: 0, heroes: [], skins: [], altArts: [], matches: rows },
    },
  };
}

let reads = 0;
const native = {
  async page() { return null; },
  async cloud() { reads++; return library(); },
};
const calls: string[] = [];
let offline = false;
let webStatus = 200;
let token: string | null = 'mock';
Object.defineProperty(globalThis, 'localStorage', {
  value: {
    getItem: (key: string) => key === 'xingshu.web.cloudToken' ? token : null,
    removeItem: (key: string) => { if (key === 'xingshu.web.cloudToken') token = null; },
  },
});
globalThis.fetch = async (url, init) => {
  calls.push(String(url));
  if (offline) throw new Error('test outage');
  if (url === '/auth/me') return Response.json({ account: { uid, platform: 'TAPTAP' } });
  if (url === '/account/data') return webStatus === 200
    ? Response.json(library()) : new Response('<html>denied</html>', { status: webStatus });
  assert.equal(url, '/api/player/public');
  const target = JSON.parse(String(init?.body)).uid;
  return Response.json({ player: { uid: target, nick: 'public', matches: [row(now - 2000)] } });
};

// One login has one library, even when several different bindings are viewed.
for (const desktop of [true, false]) {
  profileRequests.clearPrivate();
  now += PROFILE_CACHE_MS;
  if (!desktop) {
    const account = await getWebCloudIdentity(signal);
    assert.deepEqual(calls, ['/auth/me'], 'opening account binding needs no match data');
    assert.equal(bindingChannel(account?.platform)?.id, 'TAPTAP');
    assert.equal(bindingChannel('STEAM')?.id, 'STEAM_CN');
    assert.equal(bindingChannel('PHONE_CN'), undefined);
    assert.equal(bindingChannel(undefined), undefined);
  }
  for (const id of ['11111', '22222', uid, '33333']) {
    const target = { ...binding, gameUid: id };
    const result = await loadProfileHistory(target, id, signal, false, desktop ? native : undefined);
    assert.equal(result.cloudStatus, id === uid ? 'signed-in' : 'mismatch');
    assert.equal(result.history?.source, id === uid ? 'cloud' : 'public');
    assert.equal(result.history?.records.length, id === uid ? 1000 : 1);
    assert.equal(result.history?.cloudUid, id === uid ? uid : undefined);
  }
  assert.equal(calls.filter(s => s === '/auth/me').length, desktop ? 0 : 1);
  assert.equal(calls.filter(s => s === '/account/data').length, desktop ? 0 : 1);
  assert.equal(calls.filter(s => s === '/api/player/public').length, 3);
  assert.equal(reads, 1);
  calls.length = 0;
}

// When public lookup fails too, invalid credentials must not resurrect the
// old cloud result. A genuine outage can retain it and add new local games.
offline = true;
for (const [key, cloud] of [
  ['expired', async () => { throw { code: 'ACCOUNT_LOGIN_EXPIRED', message: 'expired' }; }],
  ['signed out', async () => ({ identity: null, account: null })],
  ['different player', async () => library('67890')],
  ['wrong channel', async () => library(uid, 'STEAM_GLOBAL')],
  ['wrong snapshot', async () => ({ ...library('67890'), identity: { uid } })],
] as const) {
  profileRequests.clearPrivate();
  now += PROFILE_CACHE_MS;
  const before = await loadProfileHistory(binding, key, signal, false, native);
  assert.equal(before.history?.records.length, 1000);
  const result = await loadProfileHistory(binding, key, signal, true, { ...native, cloud });
  assert.equal(result.history, undefined, key);
  assert.equal(result.failure, 'identity', key);
  assert.equal(cachedProfileHistory(key, binding)?.result.history, undefined, key);
}
profileRequests.clearPrivate();
await loadProfileHistory(binding, 'offline', signal, false, native);
const page = async () => ({
  platform: binding.platform, playerId: uid, name: 'local', level: 8, observedAt: new Date(now).toISOString(),
  matches: [row(now - 1000), rows[5]], next: null,
});
const partial = await loadProfileHistory(binding, 'offline', signal, true, {
  page, async cloud() { throw new Error('test outage'); },
});
assert.ok(partial.partial);
assert.equal(partial.history?.source, 'combined');
assert.equal(partial.history?.records.length, 1001);
const localOnly = await loadProfileHistory(binding, 'offline', signal, true, {
  page, async cloud() { throw { code: 'ACCOUNT_LOGIN_EXPIRED' }; },
});
assert.equal(localOnly.history?.source, 'local');
assert.equal(localOnly.history?.records.length, 2);
assert.equal(localOnly.history?.cloudUid, undefined);

offline = false;
for (const status of [403, 401]) {
  profileRequests.clearPrivate();
  now += PROFILE_CACHE_MS;
  webStatus = 200;
  assert.equal((await loadProfileHistory(binding, 'web', signal, false)).history?.records.length, 1000);
  webStatus = status;
  const result = loadProfileHistory(binding, 'web', signal, true);
  if (status === 401) {
    await assert.rejects(result, { name: 'AbortError' });
    assert.equal(token, null);
    // The hook starts a new read after session invalidation. It may keep
    // public records but cannot use the expired library or prompt as a guest.
    const restored = await loadProfileHistory(binding, 'web', signal, false);
    assert.equal(restored.cloudStatus, 'expired');
    assert.equal(restored.history?.source, 'public');
  } else {
    const denied = await result;
    assert.equal(denied.cloudStatus, 'forbidden');
    assert.equal(denied.history?.source, 'public');
    assert.equal(token, 'mock');
  }
  assert.equal(getWebCloudSnapshot().libraryAccount, null);
  assert.equal(profileRequests.cloudOwner, null);
  assert.ok(!cachedProfileHistory('web', binding)?.result.history?.cloudUid);
}
Date.now = originalNow;
console.log('PASS profile identity, channel choice, shared login reads, expiry and offline merge');
