import assert from 'node:assert/strict';
import {
  getPlatformAccountSnapshot, loginPlatformAccount, logoutPlatformAccount,
  refreshPlatformAccount, setPrimaryPlatformGameBinding, switchSavedPlatformAccount,
  unbindPlatformGameAccount,
} from '../shared/platformAccountClient.ts';

const storage = new Map<string, string>();
Object.defineProperty(globalThis, 'localStorage', {
  value: {
    getItem: (key: string) => storage.get(key) ?? null,
    setItem: (key: string, value: string) => storage.set(key, value),
    removeItem: (key: string) => storage.delete(key),
  },
});
const session = (id: string) => ({ token: 'test-' + id, user: { id }, gameBindings: [{ id: 'game-' + id }] });
let delay = '';
let respond!: (data: unknown, status?: number) => void;
globalThis.fetch = async (path, init) => {
  const account = new Headers(init?.headers).get('Authorization')?.slice(-1);
  if (path === delay) {
    delay = '';
    return new Promise<Response>(resolve => {
      respond = (data, status = 200) => resolve(data instanceof Response ? data : Response.json(data, { status }));
    });
  }
  if (path === '/api/platform/login') return Response.json(session(JSON.parse(String(init?.body)).username));
  if (path === '/api/platform/me') return Response.json(session(account!));
  throw new Error('Unexpected mocked route');
};
const expectAccount = (id: string) => {
  const state = getPlatformAccountSnapshot();
  assert.equal(state.user?.id, id);
  assert.equal(state.gameBindings[0]?.id, 'game-' + id);
  assert.equal(storage.get('xingshu.platform.token'), 'test-' + id);
};
for (const username of ['B', 'A']) await loginPlatformAccount({ username, password: 'mock' });

delay = '/api/platform/game-accounts/game-A/primary';
const primary = setPrimaryPlatformGameBinding('game-A');
await assert.rejects(unbindPlatformGameAccount('game-A'), /正在更新/);
await switchSavedPlatformAccount('B');
respond({ bindings: session('A').gameBindings });
await assert.rejects(primary, /账号已切换/);
expectAccount('B');

for (const status of [200, 401]) {
  await switchSavedPlatformAccount('A');
  delay = '/api/platform/me';
  const refresh = refreshPlatformAccount();
  const switching = switchSavedPlatformAccount('B');
  assert.equal(getPlatformAccountSnapshot().user, null);
  assert.equal(getPlatformAccountSnapshot().gameBindings.length, 0);
  assert.ok(await switching);
  respond(session('A'), status);
  await refresh;
  expectAccount('B');
}

// Returning to the original identity must not resurrect its earlier request.
delay = '/api/platform/game-accounts/game-B';
const remove = unbindPlatformGameAccount('game-B');
await switchSavedPlatformAccount('A');
await switchSavedPlatformAccount('B');
respond({ bindings: [] });
await assert.rejects(remove, /账号已切换/);
expectAccount('B');

delay = '/api/platform/logout';
const oldLogout = logoutPlatformAccount();
assert.equal(getPlatformAccountSnapshot().user, null);
await switchSavedPlatformAccount('A');
respond({});
await oldLogout;
expectAccount('A');

// An action-specific 403 does not revoke the whole login, but 401 must do so
// even on a binding write. A non-JSON /me response must keep the HTTP status.
for (const status of [403, 401]) {
  delay = '/api/platform/game-accounts/game-A';
  const action = unbindPlatformGameAccount('game-A');
  respond({ error: 'denied' }, status);
  await assert.rejects(action);
  if (status === 403) expectAccount('A');
}
assert.equal(getPlatformAccountSnapshot().user, null);
assert.equal(getPlatformAccountSnapshot().gameBindings.length, 0);
assert.equal(storage.has('xingshu.platform.token'), false);
assert.ok(!getPlatformAccountSnapshot().savedAccounts.some(entry => entry.user.id === 'A'));
await loginPlatformAccount({ username: 'A', password: 'mock' });
delay = '/api/platform/me';
const invalid = refreshPlatformAccount();
respond(new Response('<html>expired</html>', { status: 401 }));
await invalid;
assert.equal(getPlatformAccountSnapshot().user, null);
assert.equal(storage.has('xingshu.platform.token'), false);
console.log('PASS profile account switching, stale binding mutations, overlapping refresh and logout');
