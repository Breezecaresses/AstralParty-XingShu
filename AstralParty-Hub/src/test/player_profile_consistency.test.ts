import assert from 'node:assert/strict';
import { cachedProfileHistory, loadProfileHistory } from '../shared/profileHistoryLoader.ts';
import { getWebCloudSnapshot, refreshWebCloudState } from '../shared/webCloudClient.ts';
import { profileRequests, ProfileRateLimit } from '../shared/profileRequests.ts';
import { readNativeIdentity } from '../shared/nativeCloudIdentity.ts';

// Only synthetic responses, including the late result of a pre-sync read.
const uid = '45678';
const binding = { id: 'a', gameUid: uid, platform: 'STEAM_CN', verified: true };
const controller = new AbortController();
const now = Date.now();
const rows = Array.from({ length: 1000 }, (_, i) => ({
  time: now - 86_400_000 - 60_000 * i, heroId: 102, mapId: 1, rank: 1, replayId: String(1000000000000000 + i),
}));
const library = (matches: unknown) => ({
  identity: { uid },
  account: {
    platform: 'PHONE_CN', observedAt: new Date(now).toISOString(),
    snapshot: { playerId: Number(uid), name: 'cloud', level: 7, matches },
  },
});
const storage = new Map([['xingshu.web.cloudToken', 'mock-cloud'], ['xingshu.platform.token', 'mock-platform']]);
const local = {
  getItem: (key: string) => storage.get(key) ?? null,
  setItem: (key: string, value: string) => storage.set(key, value),
  removeItem: (key: string) => storage.delete(key),
};
Object.defineProperty(globalThis, 'localStorage', { value: local });
const wait = (ms: number) => new Promise(resolve => setTimeout(resolve, ms));
const calls: string[] = [];
let release!: (response: Response) => void;
let started!: () => void;
const held = new Promise<Response>(resolve => { release = resolve; });
const pending = new Promise<void>(resolve => { started = resolve; });
let hold = true;
let malformed = false;
globalThis.fetch = async path => {
  calls.push(String(path));
  if (path === '/auth/me') return Response.json({ account: { uid } });
  if (path === '/account/data') {
    if (hold) { hold = false; started(); return held; }
    return Response.json(library(malformed ? {} : rows));
  }
  if (path === '/api/player/public') return Response.json({ player: { uid, nick: 'public', matches: rows.slice(0, 8) } });
  throw Error('unexpected path');
};
const read = (key: string) => loadProfileHistory(binding, key, controller.signal, false);
const old = refreshWebCloudState();
await pending;
const other = refreshWebCloudState();
const profile = read('old');
await wait(5);
assert.deepEqual(calls, ['/auth/me', '/account/data'], 'ordinary reads must coalesce across pages');
const cancelled = assert.rejects(profile, { name: 'AbortError' });
await refreshWebCloudState(true);
await cancelled;
release(Response.json(library(rows.slice(0, 30))));
await Promise.all([old, other]);
await wait(5);
assert.equal(getWebCloudSnapshot().libraryAccount?.snapshot.matches?.length, 1000);
assert.equal((await read('fresh')).history?.records.length, 1000);
assert.deepEqual(calls.splice(0), ['/auth/me', '/account/data', '/auth/me', '/account/data']);

profileRequests.clearPrivate();
malformed = true;
const web = await read('bad-web');
assert.equal(web.history?.source, 'public');
assert.ok(web.partial);
assert.deepEqual(calls.splice(0), ['/auth/me', '/account/data', '/api/player/public']);
const desktop = await loadProfileHistory(binding, 'bad-desktop', controller.signal, true, {
  async page() {
    return { playerId: uid, platform: 'STEAM_CN', observedAt: new Date(now).toISOString(),
      name: 'local', level: 5, matches: rows.slice(10, 60), next: null };
  },
  // Simulate malformed IPC data without weakening the application type.
  async cloud() { return JSON.parse(JSON.stringify(library({}))); },
});
assert.equal(desktop.history?.records.length, 58);
assert.ok(desktop.history?.includesPublic && desktop.partial);
assert.deepEqual(calls.splice(0), ['/api/player/public']);

const browser = Object.assign(new EventTarget(), { localStorage: local, setTimeout });
Object.defineProperty(globalThis, 'window', { value: browser });
const platform = await import('../shared/platformAccountClient.ts');
// A public-only binding also needs a signed-in owner. No /me or public lookup
// should escape the login gate just because the binding is unverified.
assert.equal(await platform.confirmProfileBinding({ ...binding, verified: false }), false);
assert.deepEqual(calls, []);
let bindings = [binding];
let finishPrimary!: (response: Response) => void;
const primaryResponse = new Promise<Response>(resolve => { finishPrimary = resolve; });
globalThis.fetch = async path => {
  if (path === '/api/platform/game-accounts/a/primary') return primaryResponse;
  assert.equal(path, '/api/platform/me');
  calls.push(String(path));
  return Response.json({ user: { id: 'test' }, gameBindings: bindings });
};
await platform.refreshPlatformAccount();
assert.equal(platform.getPlatformAccountSnapshot().gameBindings.length, 1);
bindings = [];
const changed = () => browser.dispatchEvent(Object.assign(new Event('storage'), { key: 'xingshu.platform.bindingsChanged' }));
changed();
changed();
assert.equal(cachedProfileHistory('bad-desktop', binding), undefined, 'clear private views before the network response');
assert.equal(platform.getPlatformAccountSnapshot().gameBindings.length, 0);
await wait(190);
assert.deepEqual(calls.splice(0), ['/api/platform/me', '/api/platform/me']);

// A stale mutation result must not undo the revocation, even momentarily.
bindings = [binding];
await platform.refreshPlatformAccount();
const setting = platform.setPrimaryPlatformGameBinding('a');
bindings = [];
changed();
const counts: number[] = [];
const unsubscribe = platform.subscribePlatformAccount(() => counts.push(platform.getPlatformAccountSnapshot().gameBindings.length));
finishPrimary(Response.json({ bindings: [binding] }));
assert.deepEqual(await setting, []);
unsubscribe();
assert.ok(counts.length && counts.every(n => n === 0));
assert.deepEqual(calls.splice(0), ['/api/platform/me', '/api/platform/me']);

// Cross-device changes send no storage event. A forced check protects both
// the refresh action and the clipboard, including simultaneous subscribers.
bindings = [binding];
await platform.refreshPlatformAccount();
assert.equal(await platform.confirmProfileBinding(binding), true);
assert.deepEqual(calls.splice(0), ['/api/platform/me']);
const beforeRemoteUnlink = profileRequests.privateSession;
bindings = [];
assert.deepEqual(await Promise.all([platform.confirmProfileBinding(binding, true),
  platform.confirmProfileBinding(binding, true)]), [false, false]);
assert.deepEqual(calls.splice(0), ['/api/platform/me']);
assert.equal(platform.getPlatformAccountSnapshot().gameBindings.length, 0);
assert.ok(profileRequests.privateSession > beforeRemoteUnlink);
assert.equal(await platform.confirmProfileBinding({ ...binding, verified: false }), false);
assert.deepEqual(calls, []);
// Public records remain available to a signed-in user with this exact
// binding, and the same binding cannot be reused after a sign-out.
const publicBinding = { ...binding, verified: false };
bindings = [publicBinding];
await platform.refreshPlatformAccount();
assert.equal(await platform.confirmProfileBinding(publicBinding), true);
assert.deepEqual(calls.splice(0), ['/api/platform/me']);
storage.delete('xingshu.platform.token');
assert.equal(await platform.confirmProfileBinding(publicBinding), false);
assert.deepEqual(calls, []);
storage.set('xingshu.platform.token', 'mock-platform');

let expired = false;
Object.assign(browser, { __TAURI_INTERNALS__: {
  invoke: async (command: string) => {
    calls.push(command);
    if (expired) throw { code: 'ACCOUNT_LOGIN_EXPIRED', message: 'expired' };
    return { status: 'signed_in', account: { uid } };
  },
} });
await Promise.all(Array.from({ length: 5 }, () => readNativeIdentity()));
assert.deepEqual(calls.splice(0), ['get_cloud_account']);
assert.equal(profileRequests.cloudOwner, uid);
expired = true;
await assert.rejects(readNativeIdentity(undefined, true), /expired/);
assert.equal(profileRequests.cloudOwner, null);
assert.deepEqual(calls.splice(0), ['get_cloud_account']);
profileRequests.throttle(Date.now() + 60_000);
for (let i = 0; i < 5; i++) await assert.rejects(readNativeIdentity(), ProfileRateLimit);
assert.deepEqual(calls, [], 'identity reads also respect the shared cooldown');
console.log('PASS profile cross-tab revocation, stale responses, invalid match lists and desktop identity backoff');
