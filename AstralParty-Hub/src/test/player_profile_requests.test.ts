import assert from 'node:assert/strict';
import {
  fetchPublicPlayer, fetchWebCloudState, getWebCloudSnapshot, logoutWebCloud, refreshWebCloudState,
} from '../shared/webCloudClient.ts';

// This suite runs in its own Node process. Never use a real session or network.
const tokenKey = 'xingshu.web.cloudToken';
const storage = new Map<string, string>();
Object.defineProperty(globalThis, 'localStorage', {
  value: {
    getItem: (key: string) => storage.get(key) ?? null,
    setItem: (key: string, value: string) => storage.set(key, value),
    removeItem: (key: string) => storage.delete(key),
  },
});
globalThis.fetch = async () => { throw new Error('unexpected network request'); };
assert.equal((await fetchWebCloudState()).account, null);
storage.set(tokenKey, 'first');
let finishFirst!: (res: Response) => void;
globalThis.fetch = async () => new Promise<Response>(resolve => { finishFirst = resolve; });
const first = fetchWebCloudState();
storage.set(tokenKey, 'second');
const second = { uid: '6789', nick: '玩家' };
const library = { platform: 'PHONE_CN', snapshot: { playerId: 6789, matches: [] } };
globalThis.fetch = async (url, init) => {
  assert.equal(new Headers(init?.headers).get('Authorization'), 'Bearer second');
  if (String(url) === '/auth/me') return Response.json({ account: second });
  assert.equal(String(url), '/account/data');
  return Response.json({ identity: second, account: library });
};
await refreshWebCloudState();
finishFirst(Response.json({}, { status: 401 }));
await assert.rejects(first, /登录状态已过期/);
assert.equal(storage.get(tokenKey), 'second');
assert.equal(getWebCloudSnapshot().account?.uid, second.uid);
assert.deepEqual((await fetchWebCloudState()).libraryAccount, library);

// Dropped or mismatched responses cannot fall back to a previous private snapshot.
globalThis.fetch = async url => String(url) === '/auth/me'
  ? Response.json({ account: second })
  : Response.json({ identity: { uid: 'other' }, account: library });
await assert.rejects(fetchWebCloudState(), /不匹配/);
globalThis.fetch = async url => String(url) === '/auth/me'
  ? Response.json({ account: second })
  : Response.json({ identity: null, account: null });
await assert.rejects(fetchWebCloudState(), /不匹配/);
assert.equal(getWebCloudSnapshot().account, null);
const cancel = new AbortController();
let requests = 0;
globalThis.fetch = async () => {
  requests++;
  cancel.abort();
  return Response.json({ account: second });
};
await assert.rejects(fetchWebCloudState(cancel.signal), /已取消/);
assert.equal(requests, 1, 'cancelled auth must not start a second request');

let finishLogout!: (response: Response) => void;
globalThis.fetch = async () => new Promise<Response>(resolve => { finishLogout = resolve; });
const logout = logoutWebCloud();
storage.set(tokenKey, 'third');
finishLogout(Response.json({}));
await logout;
assert.equal(storage.get(tokenKey), 'third', 'a delayed logout cannot clear the new cloud login');

const lookup = new AbortController();
globalThis.fetch = async (url, init) => {
  assert.equal(String(url), '/api/player/public');
  assert.equal(new Headers(init?.headers).has('Authorization'), false);
  assert.ok(init?.signal instanceof AbortSignal && !init.signal.aborted, 'shared request has its own cancellation signal');
  assert.deepEqual(JSON.parse(String(init?.body)), { uid: '6789' });
  return Response.json({ error: 'slow down' }, { status: 429 });
};
await assert.rejects(fetchPublicPlayer('6789', lookup.signal), /429/);
await assert.rejects(fetchPublicPlayer('a/b'), /UID/);
assert.equal(storage.get(tokenKey), 'third');
console.log('PASS profile request isolation, cancellation and rate-limit handling');
