import assert from 'node:assert/strict';
import { profileRequests } from '../shared/profileRequests.ts';
import { qqBotAccess, qqBotGrant } from '../shared/qqBotProtocol.ts';

const disk = new Map<string, string>();
Object.defineProperty(globalThis, 'localStorage', { value: {
  getItem: (key: string) => disk.get(key) ?? null,
  setItem: (key: string, value: string) => disk.set(key, value),
  removeItem: (key: string) => disk.delete(key),
} });
Object.defineProperty(globalThis, 'window', { value: Object.assign(new EventTarget(), { setTimeout }) });
const api = await import('../shared/platformAccountClient.ts');
const qq = await import('../shared/qqBotAccess.ts');
let now = Date.now();
Date.now = () => now;
const base = { id: 'a', platform: 'STEAM_CN', gameUid: '4567', verified: true };
const offer = { version: 1, scope: 'profile.read', status: 'unlinked' } as const;
const grant = { ...offer, status: 'linked', grantId: 'grant-1', expiresAt: now + 90_000 } as const;
let access: unknown;
const binding = () => api.getPlatformAccountSnapshot().gameBindings[0];
const account = (user = 'A') => ({
  user: { id: user, username: user }, token: 'test-' + user, gameBindings: [{ ...base, qqBotAccess: access }],
});
const identity = { bindingId: 'a', platform: base.platform, gameUid: base.gameUid, scope: offer.scope };
const ticket = { requestId: 'request-12345678', code: 'ABCD234567', expiresAt: now + 120_000 };
const receipt = { ...identity, ...ticket, accessToken: 'do-not-keep' };
const result = { ...identity, grantId: grant.grantId, account: {
  platform: base.platform, observedAt: new Date(now - 1000).toISOString(),
  snapshot: { name: 'Test', playerId: 4567, level: 20, matches: [] },
} };
let respond: () => Response | Promise<Response> = () => Response.json(receipt);
const sent: { path: string; method: string; body: unknown }[] = [];
let checks = 0;
let offline = false;
globalThis.fetch = async (path, init) => {
  if (path === '/api/platform/login') return Response.json(account(JSON.parse(String(init?.body)).username));
  if (path === '/api/platform/me') {
    checks++;
    if (offline) throw new Error('offline');
    return Response.json(account());
  }
  assert.equal(new Headers(init?.headers).get('Authorization'), 'Bearer test-A');
  assert.equal(init?.cache, 'no-store');
  assert.equal(init?.redirect, 'error');
  const root = '/api/platform/game-accounts/a/qq-bot/';
  assert.ok(String(path).startsWith(root));
  sent.push({ path: String(path).slice(root.length), method: init?.method ?? 'GET',
    body: init?.body == null ? null : JSON.parse(String(init.body)) });
  return respond();
};
const login = (username: string) => api.loginPlatformAccount({ username, password: 'synthetic' });
const signal = new AbortController().signal;
await login('A');
await assert.rejects(qq.startQqBotLink(binding()), { code: 'QQ_BOT_UNAVAILABLE' });
await assert.rejects(qq.checkQqBotLink(binding()));
await assert.rejects(qq.readQqBotProfile(binding(), signal));
await assert.rejects(qq.startQqBotLink({ ...binding(), qqBotAccess: offer }));
assert.equal(sent.length + checks, 0);
for (const invalid of [{ verified: false }, { id: '../a' }, { gameUid: '0' }, { platform: 'STEAM_GLOBAL' }]) {
  assert.equal(qqBotAccess({ ...base, ...invalid, qqBotAccess: grant }), undefined);
}
for (const invalid of [{ version: 2 }, { scope: '*' }, { status: 'enabled' }, { grantId: '../g' }, { expiresAt: '2026' }]) {
  access = { ...grant, ...invalid };
  await api.refreshPlatformAccount();
  assert.equal(qqBotAccess(binding()), undefined);
}
access = offer;
await api.refreshPlatformAccount();
const ready = binding();
const first = qq.startQqBotLink(ready);
await assert.rejects(qq.startQqBotLink(ready), { code: 'QQ_BOT_BUSY' });
assert.deepEqual(await first, ticket);
assert.deepEqual(sent[0], { path: 'requests', method: 'POST', body: { scope: offer.scope, platform: base.platform, gameUid: base.gameUid } });
respond = () => new Response(null, { status: 204 });
await assert.rejects(qq.cancelQqBotLink(ready, '../bad'));
assert.equal(await qq.cancelQqBotLink(ready, ticket.requestId), 'cancelled');
assert.deepEqual(sent[1], { path: 'requests/' + ticket.requestId, method: 'DELETE', body: null });
for (const invalid of [{ code: 'a b\n' }, { gameUid: '4568' }, { expiresAt: now + 300_001 }, { expiresAt: now }]) {
  respond = () => Response.json({ ...receipt, ...invalid });
  await assert.rejects(qq.startQqBotLink(ready));
}
assert.equal(await qq.checkQqBotLink(ready), false);
const before = checks;
await assert.rejects(qq.checkQqBotLink(ready), { status: 429 });
assert.equal(checks, before);
now += 3001;
access = { ...grant, secret: 'do-not-keep' };
assert.equal(await qq.checkQqBotLink(ready), true);
const linked = binding();
assert.deepEqual(qqBotGrant(linked), grant);
await assert.rejects(qq.startQqBotLink(ready));
await assert.rejects(qq.startQqBotLink(linked));
respond = () => Response.json(result);
let deadline = 0;
const read = () => qq.readQqBotProfile(linked, signal, false, value => { deadline = value; });
assert.deepEqual((await Promise.all([read(), read()])).map(r => r?.snapshot.name), ['Test', 'Test']);
now += 12_000;
await read();
assert.equal(deadline, grant.expiresAt);
assert.equal(sent.filter(item => item.path === 'profile').length, 1);
assert.equal(profileRequests.cloudOwner, null);
assert.doesNotMatch([...disk.values()].join(''), /ABCD234567|do-not-keep|grant-1|request-12345678/);
respond = () => new Response('do-not-keep', { status: 403 });
await assert.rejects(qq.readQqBotProfile(linked, signal, true), { status: 403, message: 'QQ Bot 授权请求未完成。' });
assert.equal(api.getPlatformAccountSnapshot().user?.id, 'A');
respond = () => Response.json(result);
await read();
assert.equal(sent.filter(item => item.path === 'profile').length, 3);
now = grant.expiresAt;
await assert.rejects(read());
assert.equal(qqBotGrant(linked), undefined);
profileRequests.observeOwner('9999');
access = offer;
respond = () => Response.json({ bindings: account().gameBindings });
await qq.unlinkQqBot(linked);
assert.deepEqual(sent.at(-1), { path: 'grant', method: 'DELETE', body: { grantId: grant.grantId } });
assert.deepEqual(binding().qqBotAccess, offer);
assert.equal(profileRequests.cloudOwner, '9999');
await assert.rejects(qq.unlinkQqBot(linked));
access = { ...grant, grantId: 'grant-2', expiresAt: now + 90_000 };
await api.refreshPlatformAccount();
const renewed = binding();
offline = true;
respond = () => { throw new Error('lost response'); };
await assert.rejects(qq.unlinkQqBot(renewed));
assert.equal(binding().qqUnlinkPending, true);
assert.equal(qqBotGrant(binding()), undefined);
assert.equal(profileRequests.cloudOwner, '9999');
await assert.rejects(qq.readQqBotProfile(renewed, signal));
offline = false;
access = offer;
now += 16_000;
await api.refreshPlatformAccount();
assert.equal(binding().qqUnlinkPending, undefined);
let complete!: (value: Response) => void;
respond = () => new Promise(resolve => { complete = resolve; });
const late = qq.startQqBotLink(binding());
await login('B');
complete(Response.json(receipt));
await assert.rejects(late);
assert.equal(api.getPlatformAccountSnapshot().user?.id, 'B');
await login('A');
respond = () => new Response(null, { status: 429, headers: { 'Retry-After': '65' } });
await assert.rejects(qq.startQqBotLink(binding()), { status: 429, retryAt: now + 65_000 });
const count = sent.length;
await assert.rejects(qq.startQqBotLink(binding()));
assert.equal(sent.length, count);
now += 66_000;
respond = () => new Response(null, { status: 401 });
await assert.rejects(qq.startQqBotLink(binding()), { status: 401 });
assert.equal(api.getPlatformAccountSnapshot().user, null);
console.log('PASS QQ Bot authorization lifecycle');
