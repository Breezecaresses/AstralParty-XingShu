import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import { runInNewContext } from 'node:vm';
import { mock } from 'node:test';
import * as refreshModule from '../shared/libraryRefresh.ts';
import { inventorySnapshot, localLibraryReader } from '../shared/localLibraryRead.ts';
import { sameSnapshot, serialRefresh } from '../shared/serialRefresh.ts';
import { cloudMatchesAccount, createLibraryMerger } from '../shared/cloudLibrary.ts';
import { accountKey, defaultLibraryKey, sessionKey } from '../shared/gameLibrary.ts';
import { profileRequests as nativeRequests } from '../shared/profileRequests.ts';
import { NATIVE_LIBRARY, readNativeLibrary, rejectNativeLogin } from '../shared/profileLibrary.ts';

// Exercise the real library hook's account, polling and sync callbacks in isolation.
const source = readFileSync(new URL('../pages/player/LibraryUI.tsx', import.meta.url), 'utf8')
  .split('export function LibraryHeader')[0].replace(/^import .*$/gm, '').replace(/^export /gm, '');
const document = Object.assign(new EventTarget(), { hidden: false });
const visible = (shown: boolean) => {
  document.hidden = !shown;
  document.dispatchEvent(new Event('visibilitychange'));
};
const settle = () => new Promise(resolve => setImmediate(resolve));
const listeners = new Set<(change: string) => void>();
const owners = new Set<() => void>();
const invalidations: { change: string; keep?: string }[] = [];
const profileRequests = {
  privateSession: 1, cloudOwner: '42' as string | null,
  retryTime: () => 0, deadline: () => 0,
  subscribePrivate(fn: (change: string) => void) { listeners.add(fn); return () => listeners.delete(fn); },
  subscribeOwner(fn: () => void) { owners.add(fn); return () => owners.delete(fn); },
  clearPrivate(change: string, keep?: string) {
    invalidations.push({ change, keep });
    this.privateSession++;
    listeners.forEach(fn => fn(change));
  },
  requestError: (e: unknown) => e,
  observeOwner(uid: string | null) {
    if (uid === this.cloudOwner) return;
    this.cloudOwner = uid;
    owners.forEach(fn => fn());
  },
};
let cloudReads = 0, commands = 0;
let stage = 'ready';
let polling: (() => Promise<unknown>) | undefined;
let sessions: () => Promise<unknown[]> = async () => [];
let command: () => Promise<void> = async () => {};
const invoke = async (name: string) => {
  if (name === 'get_game_library') return [];
  assert.equal(name, 'sync_cloud_game_library');
  commands++;
  return command();
};
const state: unknown[] = [];
const effects: (() => (() => void) | undefined)[] = [];
let slot = 0;
mock.timers.enable({ apis: ['setTimeout', 'Date'], now: 1_000_000 });
const buildHook = (overrides = {}) => runInNewContext(stripTypeScriptTypes(source) + '\nuseGameLibrary;', {
  document, window: { setTimeout, clearTimeout }, setTimeout, clearTimeout, Date, Error,
  localStorage: { getItem: () => null, setItem: () => {} }, isTauri: () => true,
  ...refreshModule, profileRequests, localLibraryReader, inventorySnapshot, serialRefresh, sameSnapshot, invoke,
  api: { getRuntimeSessions: () => sessions() },
  readNativeLibrary: async () => {
    cloudReads++;
    if (polling) return polling();
    return { identity: { uid: profileRequests.cloudOwner }, sync: { status: stage, stage } };
  },
  NATIVE_LIBRARY: 'native', createLibraryMerger,
  rejectNativeLogin: () => profileRequests.observeOwner(null),
  cloudMatchesAccount: () => false, defaultLibraryKey: () => 'PHONE_CN:' + profileRequests.cloudOwner,
  useState: (initial: unknown) => {
    const i = slot++;
    if (!(i in state)) state[i] = typeof initial === 'function' ? initial() : initial;
    return [state[i], (value: unknown) => { state[i] = typeof value === 'function' ? value(state[i]) : value; }];
  },
  useSyncExternalStore: (_fn: unknown, get: () => unknown) => get(),
  useCallback: (fn: unknown) => fn,
  useRef: (initial: unknown) => state[slot++] ??= { current: initial },
  useMemo: (fn: () => unknown, deps: unknown[]) => {
    const i = slot++;
    const memo = state[i] as { deps: unknown[]; value: unknown } | undefined;
    if (memo && deps.every((dep, j) => Object.is(dep, memo.deps[j]))) return memo.value;
    const value = fn();
    state[i] = { deps, value };
    return value;
  },
  useEffect: (fn: () => () => void) => { effects.push(fn); },
  ...overrides,
});
let hook = buildHook();
const fixedOwners = owners.size, fixedListeners = listeners.size;
const render = () => { slot = 0; effects.length = 0; return hook(); };
const first = render();
// Subscribe to private changes. Passive interval scheduling is tested separately.
let cleanup = effects[0]();
function unmount() {
  cleanup?.();
  cleanup = undefined;
}
async function remount() {
  unmount();
  state.length = 0;
  const view = render();
  cleanup = effects[0]();
  await view.refresh();
  return render();
}
try {
  await first.refresh();
  assert.equal(render().isCloud, true);
  let reject!: (e: Error) => void;
  command = () => new Promise((_ok, no) => { reject = no; });
  const a = render().sync();
  profileRequests.cloudOwner = '43';
  profileRequests.clearPrivate('session');
  reject(Object.assign(new Error('old user'), { code: 'ACCOUNT_LOGIN_EXPIRED' }));
  await a;
  assert.equal(profileRequests.cloudOwner, '43', 'old request cannot log out the next account');
  assert.equal(render().notice, '');
  assert.equal(render().busy, false);

  await render().refresh();
  const second = render();
  command = async () => {};
  stage = 'running';
  await Promise.all([second.sync(), second.sync()]);
  assert.equal(commands, 2, 'one command per user action, even with a repeated callback');
  const before = cloudReads;
  visible(false);
  mock.timers.tick(60_000);
  await settle();
  assert.equal(cloudReads, before, 'a hidden page does not actively poll sync progress');
  visible(true);
  await settle();
  assert.equal(cloudReads, before + 1);
  visible(false);
  mock.timers.tick(8000);
  await settle();
  profileRequests.clearPrivate('session');
  visible(true);
  await settle();
  assert.equal(cloudReads, before + 1, 'drop deferred polls from the old session');
  assert.equal(render().busy, false);
  assert.equal(render().notice, '');

  await render().refresh();
  polling = () => new Promise((_ok, no) => { reject = no; });
  const active = render().sync();
  await settle();
  // An authenticated read can replace the observed UID without a session event.
  profileRequests.observeOwner('44');
  assert.equal(render().busy, false, 'a login change must not leave the UI waiting for old IPC');
  reject(new Error('old poll'));
  await active;
  assert.equal(render().busy, false);
  assert.equal(render().notice, '', 'do not carry the old sync error into a new account');

  polling = undefined;
  stage = 'ready';
  await render().refresh(true);
  assert.equal(render().cloud.identity.uid, '44');
  profileRequests.observeOwner('45');
  await render().refresh();
  assert.equal(render().cloud.identity?.uid, '45', 'a replacement owner cannot inherit the prior cooldown');
  let release!: () => void;
  sessions = () => new Promise(resolve => { release = () => resolve([]); });
  const slow = render().refresh(true);
  await settle();
  const session = profileRequests.privateSession;
  profileRequests.observeOwner('46');
  release();
  await slow;
  assert.equal(profileRequests.privateSession, session, 'old cloud result cannot expire the new login cache');
  sessions = async () => [];
  await render().refresh();
  assert.equal(render().cloud.identity?.uid, '46');
  profileRequests.observeOwner('47');
  profileRequests.observeOwner('46');
  assert.equal(render().cloud.identity, undefined, 'a previous login is not revived on a quick switch back');

  await render().refresh();
  const pending: (() => void)[] = [];
  command = () => new Promise(resolve => pending.push(resolve));
  const old = render().sync();
  render().select('STEAM_CN:8');
  render().select('PHONE_CN:46');
  const latest = render().sync();
  const current = profileRequests.privateSession;
  pending[0]();
  await old;
  assert.equal(profileRequests.privateSession, current, 'a superseded command cannot invalidate its successor');
  assert.equal(render().busy, true);
  pending[1]();
  await latest;
  assert.equal(render().busy, false);
  assert.equal(profileRequests.privateSession, current + 1);
  command = async () => { throw Object.assign(new Error('登录已过期'), { code: 'ACCOUNT_LOGIN_EXPIRED' }); };
  await render().sync();
  assert.equal(profileRequests.cloudOwner, null);
  assert.equal(render().notice, '登录已过期');
  profileRequests.observeOwner('48');
  assert.equal(render().notice, '', 'the prior expiry notice belongs only to its login');

  // The host can acknowledge a command after the initiating page has gone.
  const deferred: { yes: () => void; no: (reason: unknown) => void }[] = [];
  command = () => new Promise((yes, no) => deferred.push({ yes, no }));
  const departing = await remount();
  const submitted = departing.sync();
  const previousReads = cloudReads;
  const previousInvalidations = invalidations.length;
  unmount();
  deferred.shift()!.yes();
  await submitted;
  mock.timers.tick(30_000);
  await settle();
  assert.deepEqual(invalidations.slice(previousInvalidations), [{ change: 'sync', keep: undefined }]);
  assert.equal(cloudReads, previousReads, 'leaving the page does not start a second progress loop');

  const beforeReplacement = (await remount()).sync();
  const replacement = (await remount()).sync();
  const replacementSession = profileRequests.privateSession;
  deferred.shift()!.yes();
  await beforeReplacement;
  assert.equal(profileRequests.privateSession, replacementSession, 'new submission after remount owns the cache');
  assert.equal(render().busy, true);
  deferred.shift()!.yes();
  await replacement;
  assert.equal(profileRequests.privateSession, replacementSession + 1);
  assert.equal(render().busy, false);

  const beforeSignIn = render().sync();
  unmount();
  profileRequests.observeOwner('49');
  await remount();
  const newLoginSession = profileRequests.privateSession;
  deferred.shift()!.yes();
  await beforeSignIn;
  assert.equal(profileRequests.privateSession, newLoginSession, 'detached submission cannot clear a different owner');
  assert.equal(render().cloud.identity.uid, '49');
  const beforeLogout = render().sync();
  unmount();
  profileRequests.clearPrivate('session');
  await remount();
  const signedBackIn = profileRequests.privateSession;
  deferred.shift()!.yes();
  await beforeLogout;
  assert.equal(profileRequests.privateSession, signedBackIn, 'same UID but different login session');

  const failedAfterLeaving = render().sync();
  await remount();
  deferred.shift()!.no(Object.assign(new Error('stale rejection'), { code: 'ACCOUNT_LOGIN_EXPIRED' }));
  await failedAfterLeaving;
  assert.equal(profileRequests.cloudOwner, '49');
  assert.equal(render().notice, '');
  const retryable = render().sync();
  deferred.shift()!.no(new Error('offline'));
  await retryable;
  assert.equal(render().notice, 'offline');
  assert.equal(render().busy, false);
  assert.equal(profileRequests.privateSession, signedBackIn, 'neither failure invalidates the cache');

  command = async () => {};
  for (const status of ['running', 'ready']) {
    let finish!: (result: unknown) => void;
    polling = () => new Promise(resolve => { finish = resolve; });
    const inFlight = render().sync();
    await settle();
    const alreadyInvalidated = invalidations.length;
    polling = undefined;
    await remount();
    const afterRemount = cloudReads;
    finish({ identity: { uid: '49' }, sync: { status }, account: { snapshot: { playerId: 49 } } });
    await inFlight;
    mock.timers.tick(30_000);
    await settle();
    assert.equal(cloudReads, afterRemount, 'an abandoned progress request cannot schedule a follow-up');
    assert.equal(render().notice, '');
    assert.equal(render().busy, false);
    assert.deepEqual(invalidations.slice(alreadyInvalidated), status === 'ready' ? [{ change: 'sync', keep: 'native' }] : []);
  }
  let finishOldProgress!: (result: unknown) => void;
  polling = () => new Promise(resolve => { finishOldProgress = resolve; });
  const oldProgress = render().sync();
  await settle();
  polling = undefined;
  await remount();
  command = () => new Promise((yes, no) => deferred.push({ yes, no }));
  const newer = render().sync();
  const beforeReady = profileRequests.privateSession;
  finishOldProgress({ identity: { uid: '49' }, sync: { status: 'ready' }, account: { snapshot: { playerId: 49 } } });
  await oldProgress;
  assert.equal(profileRequests.privateSession, beforeReady, 'late progress cannot invalidate a newer submission');
  assert.equal(render().busy, true);
  deferred.shift()!.yes();
  await newer;
  assert.equal(render().busy, false);
  assert.equal(profileRequests.privateSession, beforeReady + 1);
  assert.equal(deferred.length, 0);

  const beforeRebind = render().sync();
  unmount();
  profileRequests.observeOwner('50');
  profileRequests.observeOwner('49');
  const afterRebind = profileRequests.privateSession;
  deferred.shift()!.yes();
  await beforeRebind;
  assert.equal(profileRequests.privateSession, afterRebind, 'a detached command cannot cross an owner round trip');

  // Use the real native cache. An accepted cloud command can arrive after a
  // different local game has already failed, succeeded or triggered a reread.
  let total = 1, savedLocal = false, failLocal = false;
  let cloudReply: unknown, device: unknown;
  hook = buildHook({
    profileRequests: nativeRequests, NATIVE_LIBRARY, readNativeLibrary, rejectNativeLogin,
    accountKey, sessionKey, defaultLibraryKey, cloudMatchesAccount,
    invoke: async (name: string) => {
      if (name === 'get_cloud_game_library') {
        cloudReads++;
        if (cloudReply) return structuredClone(cloudReply);
        return { identity: { uid: '42' }, account: { platform: 'PHONE_CN', source: 'official_account',
          snapshot: { playerId: 42, matches: [] }, official: { career: { matches: total } } } };
      }
      if (name === 'get_game_library' && device) return [device];
      if (name === 'get_game_library') return savedLocal ? [
        { platform: 'STEAM_CN', observedAt: '2026-01-02', snapshot: { playerId: 43, matches: [] } },
      ] : [];
      if (name === 'sync_game_library') {
        if (failLocal) throw new Error('offline');
        savedLocal = true;
        return;
      }
      return invoke(name);
    },
  });
  for (const action of ['offline', 'connected', 'refresh']) {
    const submitting = (await remount()).sync();
    if (action !== 'refresh') {
      failLocal = action === 'offline';
      sessions = async () => [{ boundRole: 'MAIN', connectionId: 'live', platformId: 'STEAM_CN',
        livePlayerId: 43, connectionState: 'CONNECTED' }];
      const other = await remount();
      assert.equal(other.key, 'STEAM_CN:43');
      await other.sync();
      mock.timers.tick(1000);
      await settle();
      assert.match(render().notice, failLocal ? /offline/ : /已更新/);
      sessions = async () => [];
    }
    const returning = await remount();
    if (action === 'refresh') await returning.refresh(true);
    assert.equal(render().cloud.account.official.career.matches, total);
    const beforeAck = cloudReads;
    total++;
    deferred.shift()!.yes();
    await submitting;
    assert.equal(cloudReads, beforeAck, 'detached submission never starts its own poll');
    await render().refresh();
    assert.equal(render().cloud.account.official.career.matches, total, action + ' cannot hide the accepted cloud sync');
    assert.equal(cloudReads, beforeAck + 1);
  }

  // Every progress reply crosses IPC as a new object, even if the previous
  // complete account is still attached. A different last row must still win.
  nativeRequests.clearPrivate();
  const history = Array.from({ length: 1000 }, (_, i) => ({
    time: 1000 - i, heroId: 101, mapId: 1, rank: 1, replayId: '', index: i, version: '3.4.0',
  }));
  const snapshot = { playerId: 42, matches: history };
  device = { platform: 'STEAM_CN', role: 'MAIN', observedAt: '2026-01-01', snapshot: structuredClone(snapshot) };
  const progress = { identity: { uid: '42', nick: 'old' }, sync: { status: 'ready', stage: 'done' },
    account: { platform: 'PHONE_CN', observedAt: '2026-01-02', snapshot, official: { career: { matches: 1000, wins: 9 } } } };
  cloudReply = progress;
  command = async () => {};
  const initial = await remount();
  progress.identity.nick = 'new';
  progress.sync = { status: 'running', stage: 'first' };
  await initial.sync();
  const running = render();
  assert.equal(running.busy, true);
  assert.equal(running.cloud.identity.nick, 'new');
  assert.notEqual(running.cloud.identity, initial.cloud.identity);
  assert.ok(running.account.snapshot.matches === initial.account.snapshot.matches, 'progress must preserve all 1000 rows');
  const advance = async () => { mock.timers.tick(4000); await settle(); return render(); };
  const readsAtHide = cloudReads;
  visible(false);
  progress.sync.stage = 'second';
  assert.equal((await advance()).notice, 'first');
  assert.equal(cloudReads, readsAtHide);
  visible(true);
  await settle();
  assert.equal(cloudReads, readsAtHide + 1);
  assert.equal(render().cloud.sync.stage, 'second');
  assert.equal(render().notice, 'second');
  assert.ok(render().account === running.account, 'resuming unchanged progress must not rebuild the merged account');
  history[999].rank = 2;
  const corrected = await advance();
  assert.equal(corrected.account.snapshot.matches[999].rank, 2);
  assert.equal(running.account.snapshot.matches[999].rank, 1);
  progress.account.official.career.wins++;
  const revised = await advance();
  assert.equal(revised.account.official.career.wins, 10);
  progress.sync = { status: 'ready', stage: 'done' };
  const complete = await advance();
  assert.equal(complete.busy, false);
  assert.equal(complete.notice, 'done');
  assert.ok(complete.cloud.account !== revised.cloud.account, 'the completed response is authoritative');
  progress.sync.status = 'running';
  await complete.refresh(true);
  assert.ok(render().cloud.account === complete.cloud.account, 'normal reads can also report unchanged progress');
  nativeRequests.clearPrivate();
  await render().refresh();
  assert.ok(render().cloud.account !== complete.cloud.account, 'do not reuse old objects after same-UID sign-in');
  history.push({ ...history[0], time: -1 });
  await render().refresh(true);
  assert.equal(render().cloud.account.partialMatches, true);
  assert.match(render().error, /部分战绩/);
  history.pop();
  await render().refresh(true);
  assert.equal(render().cloud.account.partialMatches, undefined);
  assert.equal(render().error, '');
} finally {
  unmount();
  assert.equal(owners.size, fixedOwners);
  assert.equal(listeners.size, fixedListeners);
  mock.timers.reset();
}
console.log('PASS library owner changes, detached submissions, remounts, retries and unchanged sync progress');
