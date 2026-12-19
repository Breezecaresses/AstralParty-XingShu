import assert from 'node:assert/strict';
import { WEB_CLOUD_MARKER, WEB_CLOUD_TOKEN, WebCloudLoginStore } from '../shared/webCloudLoginStore.ts';

// Synthetic browser storage only. No account, QR or network access.
function browserStorage() {
  const rows = new Map<string, string>();
  const fail = { read: false, write: false, setToken: false, removeToken: false };
  const storage = {
    getItem(key: string) {
      if (fail.read) throw Error('denied');
      return rows.get(key) ?? null;
    },
    setItem(key: string, value: string) {
      if (fail.write || (fail.setToken && key === WEB_CLOUD_TOKEN)) throw Error('quota');
      rows.set(key, value);
    },
    removeItem(key: string) {
      if (fail.write || (fail.removeToken && key === WEB_CLOUD_TOKEN)) throw Error('denied');
      rows.delete(key);
    },
  } as Storage;
  return { rows, fail, storage };
}
const shared = browserStorage();
const tab = browserStorage();
const otherTab = browserStorage();
const other = new WebCloudLoginStore(() => shared.storage, () => otherTab.storage);
const reload = () => new WebCloudLoginStore(() => shared.storage, () => tab.storage).read();
const events = new Map<string, (event: { key: string }) => void>();
const changed = () => events.get('storage')!({ key: WEB_CLOUD_MARKER });
Object.defineProperties(globalThis, {
  localStorage: { value: shared.storage },
  sessionStorage: { value: tab.storage },
  window: { value: { addEventListener: events.set.bind(events) } },
});
const originalNow = Date.now;
let now = Date.UTC(2026, 6, 10, 12);
Date.now = () => now;
const qr = {
  request_id: 'test-grant', login_url: 'https://124.221.176.134/login#test-grant.abcdefghijklmnop',
  qr_png: 'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/lOUAAAAASUVORK5CYII=',
  expires_in: 60,
};
let grantResponse = qr;
let issued = 'mock-qr';
let identityStatus = 200;
let identityRequests = 0;
const identity = { uid: '45678', nick: 'Mock' };
const fetchMock: typeof fetch = async (path, init) => {
  if (path === '/auth/device') {
    assert.ok(!String(init?.body).includes('rememberLogin'));
    return Response.json(grantResponse);
  }
  if (path === '/auth/device/poll') return Response.json({ status: 'succeeded', access_token: issued });
  if (path === '/auth/logout') return Response.json({});
  assert.ok(new Headers(init?.headers).get('Authorization')?.startsWith('Bearer mock-'));
  if (path === '/auth/me') {
    identityRequests++;
    if (!identityStatus) throw Error('offline');
    return Response.json({ account: identity }, { status: identityStatus });
  }
  assert.equal(path, '/account/data');
  return Response.json({ identity, account: null });
};
globalThis.fetch = fetchMock;
shared.rows.set(WEB_CLOUD_TOKEN, 'mock-legacy');
const {
  fetchWebCloudState, getWebCloudIdentity, getWebCloudSnapshot: state, logoutWebCloud,
  pollWebCloudLogin, refreshWebCloudState, retryWebCloudPersistence, setWebCloudRememberLogin, startWebCloudLogin,
} = await import('../shared/webCloudClient.ts');

assert.equal(state().hasToken, true);
assert.equal(state().rememberLogin, true);
await refreshWebCloudState();
assert.equal(state().account?.uid, identity.uid);
await setWebCloudRememberLogin(false);
assert.equal(identityRequests, 1, 'swapping storage does not reauthenticate');
assert.equal(shared.rows.has(WEB_CLOUD_TOKEN), false);
assert.equal(reload().token, 'mock-legacy');
assert.equal(other.read().token, null);
assert.ok(![...shared.rows.values()].join().includes('mock-legacy'));
await setWebCloudRememberLogin(true);
assert.equal(other.read().token, 'mock-legacy');
assert.equal(tab.rows.has(WEB_CLOUD_TOKEN), false);

for (const invalid of [
  { login_url: qr.login_url.replace('https:', 'http:') },
  { login_url: qr.login_url.replace('/login', '@example.invalid/login') },
  { login_url: qr.login_url + '\n' },
  { request_id: 'unrelated' },
  { qr_png: 'not-a-png' },
]) {
  grantResponse = { ...qr, ...invalid };
  await assert.rejects(startWebCloudLogin(), /授权地址或二维码/);
}
grantResponse = qr;
let rateAttempts = 0;
globalThis.fetch = async path => {
  assert.equal(path, '/auth/device');
  rateAttempts++;
  return new Response(null, { status: 429, headers: { 'Retry-After': '60' } });
};
await assert.rejects(startWebCloudLogin(), { code: 'RATE_LIMITED' });
await assert.rejects(startWebCloudLogin(), { code: 'RATE_LIMITED' });
assert.equal(rateAttempts, 1);
assert.equal(state().hasToken, true);
now += 61_000;
globalThis.fetch = fetchMock;
const expired = await startWebCloudLogin();
now = expired.expiresAt;
assert.equal((await pollWebCloudLogin(expired)).status, 'expired');
assert.equal(shared.rows.get(WEB_CLOUD_TOKEN), 'mock-legacy');
const delayed = await startWebCloudLogin();
globalThis.fetch = async () => {
  now = delayed.expiresAt;
  return Response.json({ status: 'succeeded', access_token: 'mock-too-late' });
};
assert.equal((await pollWebCloudLogin(delayed)).status, 'expired');
assert.equal(shared.rows.get(WEB_CLOUD_TOKEN), 'mock-legacy');
globalThis.fetch = fetchMock;
const temporary = await startWebCloudLogin(undefined, false);
const result = await pollWebCloudLogin(temporary);
assert.equal(result.status, 'succeeded');
assert.ok(!('access_token' in result));
assert.ok(!JSON.stringify(state()).includes(issued));
assert.equal(state().rememberLogin, false);
assert.equal(reload().token, issued);
assert.equal(other.read().token, null);
other.save('mock-other', true);
changed();
assert.equal(state().account, null);
assert.equal(tab.rows.has(WEB_CLOUD_TOKEN), false);
assert.equal(reload().token, 'mock-other');
await refreshWebCloudState();
const stale = await startWebCloudLogin();
other.save('mock-replacement', true);
assert.equal((await pollWebCloudLogin(stale)).status, 'superseded');
await logoutWebCloud();
assert.equal(other.read().token, 'mock-replacement', 'an old page cannot sign out a new session');
changed();

// A failed replacement must not leave the previous account behind under
// the new marker, even when a smaller write to the marker key would fit.
shared.fail.setToken = true;
issued = 'mock-unsaved';
assert.equal((await pollWebCloudLogin(await startWebCloudLogin())).status, 'succeeded');
assert.equal(state().persistenceIssue, 'write');
assert.equal(state().account?.uid, identity.uid);
assert.equal(shared.rows.has(WEB_CLOUD_TOKEN), false);
assert.equal(reload().token, null);
changed();
assert.equal(state().persistenceIssue, 'write');
shared.fail.setToken = false;
await retryWebCloudPersistence();
assert.equal(reload().token, issued);
assert.equal(state().persistenceIssue, null);
shared.fail.setToken = shared.fail.removeToken = true;
issued = 'mock-replacement-blocked';
assert.equal((await pollWebCloudLogin(await startWebCloudLogin())).status, 'succeeded');
assert.equal(state().persistenceIssue, 'clear');
assert.equal(reload().token, null, 'a tombstone hides the previous account when deletion fails');
assert.equal(reload().issue, 'clear');
shared.fail.setToken = shared.fail.removeToken = false;
await retryWebCloudPersistence();
assert.equal(reload().token, issued);
shared.fail.write = true;
await assert.rejects(setWebCloudRememberLogin(false));
assert.equal(state().rememberLogin, false);
assert.equal(state().persistenceIssue, 'clear');
shared.fail.write = false;
await retryWebCloudPersistence();
assert.equal(state().persistenceIssue, null);
assert.equal(other.read().token, null);
assert.equal(reload().token, issued);

now += 600_000;
for (const status of [0, 503, 429, 403]) {
  identityStatus = status;
  await assert.rejects(getWebCloudIdentity(undefined, true),
    status === 403 ? { code: 'ACCOUNT_LOGIN_FORBIDDEN' } : /连接|HTTP/);
  assert.equal(reload().token, issued);
  assert.equal(state().authIssue, status === 403 ? 'forbidden' : null);
  now += 600_000;
}
identityStatus = 200;
await refreshWebCloudState();
assert.equal(state().authIssue, null);
identityStatus = 401;
await assert.rejects(getWebCloudIdentity(undefined, true));
assert.equal(state().hasToken, false);
assert.equal((await fetchWebCloudState()).authIssue, 'expired');
assert.equal(reload().token, null);

identityStatus = 200;
issued = 'mock-saved';
assert.equal((await pollWebCloudLogin(await startWebCloudLogin())).status, 'succeeded');
assert.equal(state().rememberLogin, true);
assert.equal(other.read().token, issued);
let finish!: (response: Response) => void;
globalThis.fetch = async path => {
  assert.equal(path, '/auth/logout');
  return new Promise(resolve => { finish = resolve; });
};
shared.fail.write = true;
const logout = logoutWebCloud();
assert.equal(state().hasToken, false);
assert.equal(state().account, null);
assert.equal(state().persistenceIssue, 'clear');
changed();
assert.equal(state().hasToken, false);
shared.fail.write = false;
await retryWebCloudPersistence();
assert.equal(reload().token, null);
other.save('mock-new', true);
changed();
finish(new Response(null, { status: 401 }));
await logout;
assert.equal(reload().token, 'mock-new');
assert.equal(state().hasToken, true);
shared.fail.read = true;
changed();
assert.equal(state().persistenceIssue, 'read');
shared.fail.read = false;
globalThis.fetch = fetchMock;
await retryWebCloudPersistence();
assert.equal(state().persistenceIssue, null);
assert.equal(state().account?.uid, identity.uid);
// A 401 already on the wire is still valid after changing the local preference.
globalThis.fetch = async () => new Promise(resolve => { finish = resolve; });
const inFlight = getWebCloudIdentity(undefined, true);
await setWebCloudRememberLogin(false);
finish(new Response(null, { status: 401 }));
await assert.rejects(inFlight);
assert.equal(state().authIssue, 'expired');
assert.equal(reload().token, null);
globalThis.fetch = fetchMock;
now += 600_000;
const initialChecks = identityRequests;
assert.equal((await pollWebCloudLogin(await startWebCloudLogin(), undefined, 'defer')).status, 'succeeded');
assert.equal(identityRequests, initialChecks, 'a successful scan defers access to the profile or bindings tab');
assert.equal(state().account, null);
globalThis.fetch = async path => {
  assert.equal(path, '/auth/me');
  return Response.json({ error: { code: 'SESSION_REVOKED' } }, { status: 403 });
};
// Revoking a session aborts all private requests including this identity
// check. The new snapshot, not an obsolete response, provides the reason.
await assert.rejects(getWebCloudIdentity(undefined, true), { name: 'AbortError' });
assert.equal(state().authIssue, 'expired');
assert.equal(reload().token, null);
globalThis.fetch = fetchMock;
now += 600_000;

// While storage was unavailable the new login lived only in memory. The
// unchanged prior session must not reappear after access is restored.
other.save('mock-prior', true);
changed();
shared.fail.read = true;
issued = 'mock-memory';
assert.equal((await pollWebCloudLogin(await startWebCloudLogin(), undefined, 'defer')).status, 'succeeded');
assert.equal(state().persistenceIssue, 'clear');
assert.equal(shared.rows.get(WEB_CLOUD_TOKEN), 'mock-prior', 'do not mutate a session we cannot inspect');
shared.fail.read = false;
changed();
assert.equal(state().persistenceIssue, 'clear');
await retryWebCloudPersistence();
assert.equal(reload().token, issued);

for (const action of ['storage', 'retry', 'logout']) {
  shared.fail.write = shared.fail.read = true;
  issued = 'mock-failed-' + action;
  assert.equal((await pollWebCloudLogin(await startWebCloudLogin(), undefined, 'defer')).status, 'succeeded');
  assert.equal(state().persistenceIssue, 'clear');
  shared.fail.write = shared.fail.read = false;
  other.save('mock-newer-' + action, true);
  if (action === 'storage') changed();
  if (action === 'retry') await retryWebCloudPersistence();
  if (action === 'logout') await logoutWebCloud();
  assert.equal(state().persistenceIssue, null);
  assert.equal(state().hasToken, true);
  assert.equal(other.read().token, 'mock-newer-' + action);
}
other.save('mock-tab-only', false);
await logoutWebCloud();
assert.equal(other.read().token, 'mock-tab-only', 'a stale logout must respect a temporary grant in another tab');
assert.equal(state().hasToken, false);
Date.now = originalNow;
console.log('PASS web cloud sign-in storage, tab isolation, retries, authorization and expiry');
