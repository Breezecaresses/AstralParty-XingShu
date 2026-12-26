import assert from 'node:assert/strict';
import { validQqId } from '../shared/qqBotProtocol.ts';
import { retryAt, REFRESH_DELAY } from '../shared/profileRequests.ts';
import { decodeCard, encodeCard, type ProfileCard } from '../shared/profileCard.ts';
import { supportsCnLookup } from '../shared/playerProfile.ts';

// 1. validQqId allows real XingShu-Server binding IDs (`bind.<12hex>`) while rejecting traversal dots.
assert.equal(validQqId('bind.a1b2c3d4e5f6'), true);
assert.equal(validQqId('req_123:abc-456'), true);
assert.equal(validQqId('bind..bad'), false);
assert.equal(validQqId('.leading'), false);
assert.equal(validQqId('trailing.'), false);
assert.equal(validQqId('../escape'), false);

// 2. retryAt caps extreme Retry-After / HTTP-date values at 5 minutes and floors at REFRESH_DELAY.
const now = Date.UTC(2026, 6, 10, 12, 0, 0);
assert.equal(retryAt('999999999', now), now + 5 * 60_000);
assert.equal(retryAt('Thu, 01 Jan 2099 00:00:00 GMT', now), now + 5 * 60_000);
assert.equal(retryAt('1', now), now + REFRESH_DELAY);

// 3. decodeCard rejects empty name and zero-total results blocks.
const emptyNameCard: ProfileCard = { start: 20000, end: 20010, name: '' };
assert.equal(decodeCard(encodeCard(emptyNameCard)), null);
const zeroResultsCard: ProfileCard = {
  start: 20000,
  end: 20010,
  results: { total: 0, wins: 0, decided: 0, best: 0, form: [] },
};
assert.equal(decodeCard(encodeCard(zeroResultsCard)), null);

// 4. supportsCnLookup covers OEM Android CN channels and legacy IOS_CN without exposing iOS in GAME_BIND_PLATFORMS.
for (const ch of ['STEAM_CN', 'TAPTAP', 'BILIBILI', 'WEGAME', 'ANDROID_CN', 'XIAOMI', 'VIVO', 'OPPO', 'M4399', 'IOS_CN']) {
  assert.equal(supportsCnLookup(ch), true, `${ch} should support CN lookup`);
}
assert.equal(supportsCnLookup('STEAM_GLOBAL'), false);

// 5. Web cloud client + verified binding contract tests (synthetic storage + mock fetch).
const localMap = new Map<string, string>();
const sessionMap = new Map<string, string>();
const storageOf = (map: Map<string, string>) => ({
  getItem: (k: string) => map.get(k) ?? null,
  setItem: (k: string, v: string) => { map.set(k, v); },
  removeItem: (k: string) => { map.delete(k); },
} as Storage);
const listeners = new Map<string, (e: unknown) => void>();
Object.defineProperties(globalThis, {
  localStorage: { value: storageOf(localMap), configurable: true },
  sessionStorage: { value: storageOf(sessionMap), configurable: true },
  window: {
    value: {
      location: { origin: 'https://astralparty-xingshu.lanxichaxu.cn', protocol: 'https:' },
      addEventListener: (k: string, fn: (e: unknown) => void) => listeners.set(k, fn),
      removeEventListener: (k: string) => listeners.delete(k),
      setTimeout,
    },
    configurable: true,
  },
});

const { WEB_CLOUD_TOKEN } = await import('../shared/webCloudLoginStore.ts');
const { TOKEN_STORAGE_KEY } = await import('../shared/platformLoginStore.ts');
localMap.set(WEB_CLOUD_TOKEN, 'mock-game-tok-1');
localMap.set(TOKEN_STORAGE_KEY, 'mock-plat-token-1234567890');

let meMode: 'ok' | 'legacy-400-expired' | 'other-400' = 'legacy-400-expired';
let qrLoginUrl = 'https://astralparty-xingshu.lanxichaxu.cn/login#req-domain-01.abcdefghijklmnop';
let lastGameTokenHeader: string | null = null;
let bindShouldExpireGame = false;
const samplePng = 'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/lOUAAAAASUVORK5CYII=';

globalThis.fetch = (async (input: RequestInfo | URL, init?: RequestInit) => {
  const url = String(input);
  const headers = new Headers(init?.headers);
  if (url.endsWith('/auth/device')) {
    return Response.json({ request_id: 'req-domain-01', login_url: qrLoginUrl, qr_png: samplePng, expires_in: 60 });
  }
  if (url.endsWith('/auth/me')) {
    if (meMode === 'legacy-400-expired') {
      return Response.json({ error: 'Login session expired' }, { status: 400 });
    }
    if (meMode === 'other-400') {
      return Response.json({ error: 'Invalid query parameter' }, { status: 400 });
    }
    return Response.json({ account: { uid: '123456', nick: '测试玩家', platform: 'STEAM_CN' } });
  }
  if (url.endsWith('/account/data')) {
    return Response.json({ identity: { uid: '123456', nick: '测试玩家' }, account: null });
  }
  if (url.endsWith('/api/platform/me')) {
    return Response.json({
      user: { id: 'u1', uid: 1, username: 'tester', displayName: 'Tester', email: '', bio: '', avatarColor: '#f02878', role: 'user', createdAt: 1, updatedAt: 1 },
      gameBindings: [],
      follows: [],
      bookmarks: [],
      reactions: {},
      collections: [],
    });
  }
  if (url.endsWith('/api/platform/game-accounts')) {
    lastGameTokenHeader = headers.get('X-Game-Auth-Token');
    if (bindShouldExpireGame) {
      return Response.json({ code: 'GAME_AUTH_EXPIRED', error: '游戏云端授权已过期，请重新扫码登录后再核验绑定。' }, { status: 400 });
    }
    return Response.json({
      binding: { id: 'bind.0123456789ab', gameUid: '123456', gameNick: '测试玩家', platform: 'STEAM_CN', platformLabel: 'Steam 国服', isPrimary: true, verified: true, verifiedSource: 'game_oauth', boundAt: 1000 },
      bindings: [{ id: 'bind.0123456789ab', gameUid: '123456', gameNick: '测试玩家', platform: 'STEAM_CN', platformLabel: 'Steam 国服', isPrimary: true, verified: true, verifiedSource: 'game_oauth', boundAt: 1000 }],
    }, { status: 201 });
  }
  throw new Error('Unexpected fetch: ' + url);
}) as typeof fetch;

const webCloud = await import('../shared/webCloudClient.ts');
const platform = await import('../shared/platformAccountClient.ts');

// 5a. Legacy HTTP 400 "Login session expired" transitions web cloud cleanly to expired instead of network error deadlock.
await webCloud.refreshWebCloudState();
assert.equal(webCloud.getWebCloudSnapshot().hasToken, false);
assert.equal(webCloud.getWebCloudSnapshot().authIssue, 'expired');

// 5b. Official domain login URL is accepted; untrusted HTTPS domain is rejected.
qrLoginUrl = 'https://astralparty-xingshu.lanxichaxu.cn/login#req-domain-01.abcdefghijklmnop';
const okGrant = await webCloud.startWebCloudLogin();
assert.equal(okGrant.loginUrl, qrLoginUrl);

qrLoginUrl = 'https://evil.example/login#req-domain-01.abcdefghijklmnop';
await assert.rejects(webCloud.startWebCloudLogin(), /授权地址或二维码/);

// 5c. Non-expired HTTP 400 does NOT clear the active cloud token.
localMap.set(WEB_CLOUD_TOKEN, 'mock-game-tok-2');
listeners.get('storage')?.({ key: 'xingshu.web.cloud.login.v1' });
meMode = 'ok';
await webCloud.refreshWebCloudState();
assert.equal(webCloud.getWebCloudSnapshot().account?.uid, '123456');
assert.equal(webCloud.readActiveWebCloudTokenForVerify(), 'mock-game-tok-2');

meMode = 'other-400';
await webCloud.refreshWebCloudState();
assert.equal(webCloud.readActiveWebCloudTokenForVerify(), 'mock-game-tok-2', 'non-expired 400 must not clear cloud token');

// 5d. Verified binding attaches X-Game-Auth-Token and updates binding to verified: true; GAME_AUTH_EXPIRED expires game cloud without logging out platform.
assert.equal(platform.GAME_BIND_PLATFORMS.some(p => /ios/i.test(p.id)), false);
await platform.refreshPlatformAccount();
const verifiedBindings = await platform.bindVerifiedPlatformGameAccount({
  gameUid: '123456',
  gameNick: '测试玩家',
  platform: 'STEAM_CN',
  setPrimary: true,
});
assert.equal(lastGameTokenHeader, 'mock-game-tok-2');
assert.equal(verifiedBindings[0]?.verified, true);
assert.equal(verifiedBindings[0]?.verifiedSource, 'game_oauth');

bindShouldExpireGame = true;
await assert.rejects(
  platform.bindVerifiedPlatformGameAccount({ gameUid: '123456', platform: 'STEAM_CN' }),
  /游戏云端授权已过期/,
);
assert.equal(webCloud.getWebCloudSnapshot().authIssue, 'expired');
assert.equal(webCloud.readActiveWebCloudTokenForVerify(), null);
assert.equal(platform.getPlatformAccountSnapshot().token, 'mock-plat-token-1234567890', 'expired game token must not log out platform session');

console.log('PASS PR #6 hardening regressions (validQqId, retryAt cap, decodeCard, legacy 400 expiry, trusted login origin, verified bind)');
