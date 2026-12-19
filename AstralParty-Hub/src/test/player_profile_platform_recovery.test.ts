import assert from 'node:assert/strict';

// Each module instance has its own listeners and in-memory session. The
// backing store and mock API behave like tabs of the same origin.
const tokenKey = 'xingshu.platform.token';
const savedKey = 'xingshu.platform.savedAccounts';
const storage = new Map<string, string>();
Object.defineProperty(globalThis, 'localStorage', { value: {
  getItem: (key: string) => storage.get(key) ?? null,
  setItem: (key: string, value: string) => storage.set(key, value),
  removeItem: (key: string) => storage.delete(key),
} });
const tab = async (label: string) => {
  const events = Object.assign(new EventTarget(), { setTimeout });
  Object.defineProperty(globalThis, 'window', { configurable: true, value: events });
  const api: typeof import('../shared/platformAccountClient.ts') =
    await import('../shared/platformAccountClient.ts?profile-tab=' + label);
  const changed = (key: string | null) => events.dispatchEvent(Object.assign(new Event('storage'), { key }));
  return { ...api, events, changed };
};
const binding = { id: 'one', platform: 'STEAM_CN', gameUid: '12345', verified: true };
const account = (id: string) => ({ token: 'mock-' + id, user: { id }, gameBindings: [binding] });
let reads = 0;
let respond: (id: string) => Response = id => Response.json(account(id));
globalThis.fetch = async (path, init) => {
  if (path === '/api/platform/login') return Response.json(account(JSON.parse(String(init?.body)).username));
  if (path === '/api/platform/logout') throw new Error('simulated offline logout');
  assert.equal(path, '/api/platform/me');
  reads++;
  return respond(new Headers(init?.headers).get('Authorization')!.slice(-1));
};
const login = (username: string) => ({ username, password: 'mock' });
const savedIds = () => JSON.parse(storage.get(savedKey) || '[]').map((item: { user: { id: string } }) => item.user.id);
const first = await tab('a');
await first.loginPlatformAccount(login('A'));
const other = await tab('b');
await other.refreshPlatformAccount();
await first.logoutPlatformAccount();
// The token notification may precede the saved list notification.
other.changed(tokenKey);
assert.deepEqual(other.getPlatformAccountSnapshot().savedAccounts, []);
await other.loginPlatformAccount(login('B'));
assert.deepEqual(savedIds(), ['B']);
assert.equal(await other.switchSavedPlatformAccount('A'), false);

// Pending events cannot make a removed login selectable or resurrect it
// via the next profile refresh.
await other.loginPlatformAccount(login('C'));
assert.deepEqual(savedIds(), ['C', 'B']);
first.removeSavedPlatformAccount('B');
assert.equal(await other.switchSavedPlatformAccount('B'), false);
await other.refreshPlatformAccount();
assert.deepEqual(savedIds(), ['C']);
other.changed(savedKey);
assert.deepEqual(other.getPlatformAccountSnapshot().savedAccounts.map(entry => entry.user.id), ['C']);
storage.clear();
other.changed(null);
assert.equal(other.getPlatformAccountSnapshot().user, null);
assert.deepEqual(other.getPlatformAccountSnapshot().savedAccounts, []);

const originalNow = Date.now;
let now = Date.UTC(2026, 5, 1);
Date.now = () => now;
const wait = (ms: number) => new Promise(resolve => setTimeout(resolve, ms));
storage.set(tokenKey, 'mock-A');
const cold = await tab('cold');
reads = 0;
respond = () => { throw new Error('offline'); };
await cold.refreshPlatformAccount();
assert.equal(cold.getPlatformAccountSnapshot().recoveryPending, true);
assert.equal(cold.getPlatformAccountSnapshot().user, null);
assert.equal(storage.get(tokenKey), 'mock-A');
await cold.refreshPlatformAccount();
assert.equal(reads, 1);
now += 16_000;
respond = id => Response.json(account(id));
for (const event of ['online', 'focus', 'pageshow']) cold.events.dispatchEvent(new Event(event));
await wait(190);
assert.equal(reads, 2);
assert.equal(cold.getPlatformAccountSnapshot().user?.id, 'A');
assert.equal(cold.getPlatformAccountSnapshot().recoveryPending, false);

const force = () => cold.confirmProfileBinding(binding, true);
assert.deepEqual(await Promise.all([force(), force(), force()]), [true, true, true]);
assert.equal(reads, 3);
assert.equal(await force(), true);
assert.equal(reads, 3);
now += 5_000;
// Rate-limit responses may be HTML, with either seconds or an HTTP date.
for (const header of ['120', new Date(now + 210_000).toUTCString()]) {
  const until = header === '120' ? now + 120_000 : Date.parse(header);
  const before = reads;
  respond = () => new Response('<html>slow down</html>', { status: 429, headers: { 'Retry-After': header } });
  assert.equal(await force(), false);
  assert.equal(cold.profileBindingRetryAt(), until);
  now = until - 1;
  await cold.refreshPlatformAccount();
  assert.equal(await force(), false);
  assert.equal(reads, before + 1);
  now++;
}
respond = () => new Response(null, { status: 401 });
assert.equal(await force(), false);
assert.equal(cold.getPlatformAccountSnapshot().recoveryPending, false);
assert.equal(storage.has(tokenKey), false);
assert.equal(cold.getPlatformAccountSnapshot().user, null);

const burst = await tab('burst');
await burst.loginPlatformAccount(login('B'));
respond = id => Response.json(account(id));
reads = 0;
for (let i = 0; i < 30; i++) await burst.refreshPlatformAccount();
assert.equal(reads, 20);
assert.equal(burst.profileBindingRetryAt(), now + 60_000);
now += 60_000;
await burst.refreshPlatformAccount();
assert.equal(reads, 21);
Date.now = originalNow;
console.log('PASS profile cross-tab credentials, cold-start recovery, forced checks and platform backoff');
