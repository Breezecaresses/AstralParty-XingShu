import assert from 'node:assert/strict';
import { loadProfileHistory, cachedProfileHistory } from '../shared/profileHistoryLoader.ts';
import { profileRequests } from '../shared/profileRequests.ts';
import { readNativeIdentity } from '../shared/nativeCloudIdentity.ts';
import { readNativeLibrary } from '../shared/profileLibrary.ts';

const signal = new AbortController().signal;
const uid = '31415';
const binding = { platform: 'STEAM_CN', gameUid: uid, verified: true };
const now = Date.now();
const match = (age: number) => ({
  time: now - age, heroId: 102, mapId: 1, rank: 1, index: 0, replayId: '', version: '1',
});
const local = {
  playerId: uid, platform: binding.platform, level: 8, name: 'device',
  matches: [match(600_000)], observedAt: new Date(now - 600_000).toISOString(), next: null,
};
const library = {
  identity: { uid }, account: {
    platform: 'PHONE_CN', role: 'MAIN', observedAt: new Date(now - 900_000).toISOString(),
    snapshot: { playerId: Number(uid), name: 'private', level: 2, exp: 0, heroes: [], skins: [], altArts: [],
      matches: [match(900_000)] },
    official: { inventory: [], heroUsage: [{ id: 102, fightCount: 123, doneCount: 120, winCount: 60 }] },
  },
};
let publicReads = 0, publicOffline = false;
globalThis.fetch = async path => {
  assert.equal(path, '/api/player/public');
  publicReads++;
  if (publicOffline) throw new Error('test outage');
  return Response.json({ player: { uid, nick: 'public', matches: [match(30_000)] } });
};
const native = { async page() { return local; }, async cloud() { return library; } };
const read = (force: boolean, source: Parameters<typeof loadProfileHistory>[4] = native) =>
  loadProfileHistory(binding, 'active', signal, force, source);
const initial = await read(false);
assert.equal(initial.cloudStatus, 'signed-in');
assert.equal(initial.history?.records.length, 3);
assert.equal(initial.history?.careerHeroes?.[0].winCount, 60);
assert.equal((await read(false)).history, initial.history);
assert.equal(publicReads, 1);

// An outage may fall back to the last good combined view. A later denial
// must still have the original non-cloud data available, even offline.
publicOffline = true;
const unavailable = async () => { throw new Error('offline'); };
const outage = await read(true, { page: unavailable, cloud: unavailable });
assert.equal(outage.cloudStatus, 'network');
assert.equal(outage.history?.records.length, 3);
assert.equal(profileRequests.cloudOwner, uid);
for (const [code, status] of [
  ['ACCOUNT_LOGIN_EXPIRED', 'expired'], ['ACCOUNT_LOGIN_FORBIDDEN', 'forbidden'],
  ['ACCOUNT_LOGIN_CHANGED', 'mismatch'], ['ACCOUNT_LOGIN_STORAGE', 'storage'],
]) {
  const denied = await read(true, { page: unavailable, async cloud() { throw { code }; } });
  assert.equal(denied.cloudStatus, status);
  assert.equal(denied.history?.cloudUid, undefined);
  assert.equal(denied.history?.careerHeroes, undefined);
  assert.deepEqual(denied.history?.records.map(r => r.time), [now - 30_000, now - 600_000]);
  assert.equal(cachedProfileHistory('active', binding)?.result.history?.cloudUid, undefined);
  assert.equal(profileRequests.cloudOwner, null);
  publicOffline = false;
  assert.equal((await read(true)).cloudStatus, 'signed-in');
  publicOffline = true;
}

// A fresh on-device game only needs one shared identity check. Neither
// signed-out nor mismatched identities should cause a library download.
let identities = 0;
const callsBefore = publicReads;
const mockIpc = {
  invoke: async (command: string) => {
    assert.equal(command, 'get_cloud_account');
    identities++;
    return { status: 'signed_out' };
  },
};
Object.defineProperty(globalThis, 'window', { value: { __TAURI_INTERNALS__: mockIpc } });
profileRequests.clearPrivate();
let downloads = 0;
const fresh = {
  async page() { return { ...local, matches: [match(1000)] }; },
  identify: readNativeIdentity,
  async cloud() { downloads++; return library; },
};
const results = await Promise.all([read(false, fresh), read(false, fresh)]);
assert.ok(results.every(item => item.cloudStatus === 'signed-out' && item.history?.source === 'local'));
assert.equal(identities, 1);
profileRequests.observeOwner('99999');
assert.equal((await read(false, fresh)).cloudStatus, 'mismatch');
assert.equal(downloads, 0);
assert.equal(publicReads, callsBefore);

// Even when neither request knew the account yet, a delayed library response
// cannot reverse the newer revocation from the identity request.
profileRequests.clearPrivate();
let finish!: (data: typeof library) => void;
const held = readNativeLibrary(() => new Promise(resolve => { finish = resolve; }));
mockIpc.invoke = async () => { throw { code: 'ACCOUNT_LOGIN_EXPIRED' }; };
await assert.rejects(readNativeIdentity(), { code: 'ACCOUNT_LOGIN_EXPIRED' });
finish(library);
await assert.rejects(held, { name: 'AbortError' });
assert.equal(profileRequests.cloudOwner, null);

// In the reverse order, a successful identity response does not overrule
// the same session's subsequent access denial from a parallel library read.
profileRequests.clearPrivate();
let deny!: (reason: unknown) => void;
const deniedLibrary = readNativeLibrary(() => new Promise((_, reject) => { deny = reject; }));
mockIpc.invoke = async () => ({ status: 'signed_in', account: { uid } });
assert.equal((await readNativeIdentity())?.uid, uid);
deny({ code: 'ACCOUNT_LOGIN_FORBIDDEN' });
await assert.rejects(deniedLibrary, { code: 'ACCOUNT_LOGIN_FORBIDDEN' });
assert.equal(profileRequests.cloudOwner, null);

profileRequests.clearPrivate();
const limited = await read(true, { ...native, async cloud() { throw { code: 'PROFILE_RATE_LIMIT' }; } });
assert.equal(limited.cloudStatus, 'limit');
assert.equal(limited.history?.source, 'local');
assert.equal(publicReads, callsBefore);
assert.equal((await loadProfileHistory({ ...binding, verified: false }, 'typed', signal, false, native)).cloudStatus, undefined);
assert.equal((await loadProfileHistory({ ...binding, platform: 'STEAM_GLOBAL' }, 'global', signal, false)).cloudStatus, undefined);
console.log('PASS profile cloud status, standalone fallback, cold sign-in checks and late revocation');
