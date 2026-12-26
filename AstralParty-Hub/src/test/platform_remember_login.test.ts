import assert from 'node:assert/strict';

// Each module instance represents a new page. Storage and IPC below use only
// fixtures. No browser profile, Windows credentials or external API involved.
const tokenKey = 'xingshu.platform.token';
const savedKey = 'xingshu.platform.savedAccounts';
const local = new Map<string, string>();
let session = new Map<string, string>();
let disk: string | null = null;
let failWrite = false, failRead = false, offline = false, expired = false;
let reads = 0, checks = 0, writes = 0;
let lastRestore: boolean | undefined, lastTemporary: string | null | undefined;
let delayRead: Promise<void> | undefined, delayWrite: Promise<void> | undefined;
let index = 0;
const fixture = (id: string) => ({
  token: 'fixture-' + id,
  user: { id, username: id, displayName: 'user ' + id, email: 'private-email', bio: 'private-bio', avatarColor: '#aaaaaa' },
  gameBindings: [{ id: 'binding-' + id }],
});
const storage = (map: Map<string, string>) => ({
  getItem: (key: string) => map.get(key) ?? null,
  setItem: (key: string, value: string) => {
    if (map === local && failWrite && !desktop) throw new Error('Storage disabled');
    map.set(key, value);
  },
  removeItem: (key: string) => map.delete(key),
});
let desktop = false;
const ipc = {
  async invoke(command: string, args: { value?: string | null; restoreForObserver?: boolean; temporaryToken?: string | null }) {
    lastTemporary = args?.temporaryToken;
    if (command === 'get_platform_login_state') {
      lastRestore = args?.restoreForObserver;
      reads++;
      const current = disk;
      if (delayRead) await delayRead;
      if (failRead) throw new Error('unreadable');
      return current;
    }
    assert.equal(command, 'set_platform_login_state');
    writes++;
    if (delayWrite) await delayWrite;
    if (failWrite) throw new Error('locked');
    disk = args.value ?? null;
  },
};
async function open(restart = true) {
  if (restart) session = new Map();
  Object.assign(globalThis, { localStorage: storage(local), sessionStorage: storage(session), isTauri: desktop,
    window: Object.assign(new EventTarget(), { setTimeout, __TAURI_INTERNALS__: ipc }) });
  const mod: typeof import('../shared/platformAccountClient.ts') =
    await import('../shared/platformAccountClient.ts?remember=' + (++index));
  return mod;
}
globalThis.fetch = async (input, init) => {
  const path = new URL(String(input), 'http://example.test').pathname;
  if (offline) throw new Error('offline');
  if (path === '/api/platform/login' || path === '/api/platform/register') {
    const body = JSON.parse(String(init?.body));
    assert.ok(!('rememberLogin' in body), 'local preference must not enter the server request');
    assert.equal(body.clientType, desktop ? 'desktop' : 'web');
    return Response.json(fixture(body.username));
  }
  if (path === '/api/platform/logout') return Response.json({});
  assert.equal(path, '/api/platform/me');
  checks++;
  if (expired) return new Response('expired', { status: 401 });
  return Response.json(fixture(new Headers(init?.headers).get('Authorization')!.split('fixture-')[1]));
};
const credentials = (username: string, rememberLogin?: boolean) => ({ username, password: 'fixture-password', rememberLogin });
const persisted = () => String(disk ?? '') + JSON.stringify([...local]);
function reset() {
  disk = null;
  local.clear();
  session.clear();
  offline = expired = failRead = failWrite = false;
  reads = checks = writes = 0;
  delayRead = delayWrite = undefined;
}

for (desktop of [false, true]) {
  reset();
  let api = await open();
  await api.registerPlatformAccount(credentials('A'));
  await api.loginPlatformAccount(credentials('B'));
  assert.ok(api.getPlatformAccountSnapshot().rememberLogin);
  assert.doesNotMatch(persisted(), /fixture-password|private-email|private-bio|binding-/);
  if (desktop) {
    assert.ok(disk);
    assert.doesNotMatch(JSON.stringify([...local, ...session]), /fixture-[AB]/);
  } else assert.equal(local.get(tokenKey), 'fixture-B');
  assert.equal(session.has(tokenKey), false);
  const savedWrites = writes;
  api = await open();
  assert.equal(api.getPlatformAccountSnapshot().user, null, 'never trust a cached user');
  const [a, b] = await Promise.all([api.refreshPlatformAccount(), api.refreshPlatformAccount()]);
  assert.equal(a.user?.id, 'B');
  assert.equal(b.gameBindings[0].id, 'binding-B');
  assert.equal(checks, 1);
  assert.equal(writes, savedWrites, '/me must not write credentials');
  assert.equal(reads, desktop ? 2 : 0);
  if (desktop) {
    assert.equal(lastRestore, true);
    assert.equal(lastTemporary, null);
  }
  await api.setRememberLogin(false);
  if (desktop) assert.equal(lastTemporary, 'fixture-B');
  assert.equal(api.getPlatformAccountSnapshot().user?.id, 'B');
  assert.equal(api.getPlatformAccountSnapshot().rememberLogin, false);
  assert.doesNotMatch(persisted(), /fixture-B/);
  assert.match(persisted(), /fixture-A/);
  api = await open(false);
  assert.equal((await api.refreshPlatformAccount()).user?.id, 'B', 'this session still supports reload');
  if (desktop) assert.equal(lastTemporary, 'fixture-B');
  assert.equal(api.getPlatformAccountSnapshot().rememberLogin, false);
  assert.doesNotMatch(persisted(), /fixture-B/);
  api = await open();
  assert.equal((await api.refreshPlatformAccount()).user, null, 'no fallback to an unrelated account');
  assert.ok(await api.switchSavedPlatformAccount('A'));
  await api.loginPlatformAccount(credentials('B', false));
  assert.doesNotMatch(persisted(), /fixture-B/);
  await api.setRememberLogin(true);
  assert.equal(session.has(tokenKey), false);
  assert.match(persisted(), /fixture-B/);
  await api.removeSavedPlatformAccount('A');
  assert.doesNotMatch(persisted(), /fixture-A/);
  api = await open();
  assert.equal((await api.refreshPlatformAccount()).user?.id, 'B');
  assert.equal(await api.switchSavedPlatformAccount('A'), false);
  offline = true;
  await api.logoutPlatformAccount();
  assert.doesNotMatch(persisted(), /fixture-/);
  offline = false;
  api = await open();
  assert.equal((await api.refreshPlatformAccount()).user, null);
  await api.loginPlatformAccount(credentials('C'));
  api = await open();
  expired = true;
  assert.equal((await api.refreshPlatformAccount()).user, null);
  assert.doesNotMatch(persisted(), /fixture-C/);
  assert.equal(session.has(tokenKey), false);
  expired = false;
  failWrite = true;
  await api.loginPlatformAccount(credentials('D'));
  assert.equal(api.getPlatformAccountSnapshot().persistenceIssue, 'write');
  assert.equal((await api.refreshPlatformAccount()).user?.id, 'D');
  failWrite = false;
  await api.retryPlatformLoginPersistence();
  assert.equal(api.getPlatformAccountSnapshot().persistenceIssue, null);
  api = await open();
  assert.equal((await api.refreshPlatformAccount()).user?.id, 'D');
}

desktop = false;
reset();
let api = await open();
await api.loginPlatformAccount(credentials('temporary', false));
const duplicate = new Map(session);
assert.ok(!local.has(tokenKey) && !local.has(savedKey));
await api.logoutPlatformAccount();
session = duplicate;
api = await open(false);
assert.equal((await api.refreshPlatformAccount()).user, null, 'duplicated tab cannot restore a revoked session');

reset();
const stale = await open();
await stale.loginPlatformAccount(credentials('A'));
await stale.loginPlatformAccount(credentials('B'));
const active = await open();
assert.ok(await active.switchSavedPlatformAccount('A'));
assert.equal(await stale.removeSavedPlatformAccount('A'), false);
assert.equal(local.get(tokenKey), 'fixture-A', 'a stale picker cannot sign out the new active account');
assert.equal(stale.getPlatformAccountSnapshot().user?.id, 'A');
await active.loginPlatformAccount(credentials('temporary', false));
const temporarySession = session;
const separate = await open();
await separate.removeSavedPlatformAccount('B');
assert.doesNotMatch(persisted(), /fixture-B/);
session = temporarySession;
api = await open(false);
assert.equal((await api.refreshPlatformAccount()).user?.id, 'temporary', 'editing the picker preserves another tab’s temporary login');

desktop = true;
reset();
api = await open();
await api.loginPlatformAccount(credentials('A'));
failWrite = true;
await api.logoutPlatformAccount();
assert.equal(api.getPlatformAccountSnapshot().persistenceIssue, 'clear');
assert.equal(api.getPlatformAccountSnapshot().user, null);
api = await open();
assert.equal((await api.refreshPlatformAccount()).user, null, 'do not reuse a locked old native file');
assert.equal(lastRestore, false, 'a pending deletion must also block automatic yield with the old identity');
assert.equal(lastTemporary, null);
failWrite = false;
await api.retryPlatformLoginPersistence();
assert.equal(disk, null);
await api.loginPlatformAccount(credentials('B'));
failRead = true;
api = await open();
const failed = await api.refreshPlatformAccount();
assert.equal(failed.user, null);
assert.equal(failed.persistenceIssue, 'read');
failRead = false;

let resume!: () => void;
delayRead = new Promise(resolve => { resume = resolve; });
api = await open();
const startup = api.refreshPlatformAccount();
await api.logoutPlatformAccount();
resume();
assert.equal((await startup).user, null, 'late startup cannot overwrite logout');
delayRead = undefined;
await api.loginPlatformAccount(credentials('A'));
delayWrite = new Promise(resolve => { resume = resolve; });
const disable = api.setRememberLogin(false);
const enable = api.setRememberLogin(true);
const logout = api.logoutPlatformAccount();
assert.equal(api.getPlatformAccountSnapshot().user, null);
resume();
await Promise.all([disable, enable, logout]);
assert.equal(disk, null, 'writes commit in account-action order');
assert.equal(session.has(tokenKey), false);
console.log('PASS remember platform login, web/desktop restart, temporary sessions, blocked storage and logout races');
