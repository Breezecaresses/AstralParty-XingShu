import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import { mock } from 'node:test';
import { runInNewContext } from 'node:vm';
import { launcherAction, type LauncherSession } from '../pages/launcher/launcherModel.ts';
import { selectedRuntimeSessions } from '../pages/runtime/selectedRuntimeSessions.ts';
import { sameSnapshot, serialRefresh, sharedCheck } from '../shared/serialRefresh.ts';
import { errorText, isCoreConflict, isGameGone, saysGameGone } from '../xs/launcher/errorText.ts';
import { adaptReady, bytesDone, installStep, missedUpdate, pausedUntil, skippedDisk, skippedStays, skippedTitle } from '../xs/launcher/pluginIssue.ts';

function deferred<T>() {
  let resolve!: (value: T) => void;
  let reject!: (error: unknown) => void;
  const promise = new Promise<T>((yes, no) => { resolve = yes; reject = no; });
  return { promise, resolve, reject };
}

// The launch button, focus event and diagnostics can all ask about the same installation.
const calls: { id: string; force: boolean; job: ReturnType<typeof deferred<string>> }[] = [];
const check = sharedCheck((id, force) => {
  const job = deferred<string>();
  calls.push({ id, force, job });
  return job.promise;
});
const first = check.read('a');
assert.equal(check.pendingFor('a'), first);
assert.equal(check.pendingFor('b'), undefined);
for (let i = 0; i < 20; i++) assert.equal(check.read('a'), first);
const forced = check.read('a', true);
assert.equal(check.pendingFor('a'), forced);
assert.equal(check.read('a'), forced);
assert.equal(check.read('a', true), forced);
assert.deepEqual(calls.map(({ id, force }) => [id, force]), [['a', false], ['a', true]]);
calls[0].job.reject(new Error('old directory missing'));
assert.equal(await first, undefined);
assert.equal(check.read('a'), forced, 'old failure must not clear the new request');
calls[1].job.resolve('installed');
assert.equal(await forced, 'installed');
assert.equal(check.pendingFor('a'), undefined);

const beforeChange = check.read('a');
check.invalidate();
assert.equal(check.pendingFor('a'), undefined);
const afterChange = check.read('a');
calls[3].job.resolve('removed');
assert.equal(await afterChange, 'removed');
calls[2].job.resolve('installed');
assert.equal(await beforeChange, undefined, 'late success after a plugin change');

const oldTarget = check.read('a');
const otherTarget = check.read('b');
const back = check.read('a');
calls[4].job.resolve('old a');
calls[5].job.resolve('b');
calls[6].job.reject(new Error('current failure'));
await assert.rejects(back, /current failure/);
assert.deepEqual(await Promise.all([oldTarget, otherTarget]), [undefined, undefined]);
const retry = check.read('a');
calls[7].job.resolve('new a');
assert.equal(await retry, 'new a');

// A local Steam probe cannot satisfy a normal read or outlive a file change.
const verified = deferred<string>();
const steam = sharedCheck(() => verified.promise);
const local = deferred<string>();
const localRead = steam.read('steam', false, () => local.promise);
assert.equal(steam.read('steam', false, () => assert.fail('duplicate probe')), localRead);
const regular = steam.read('steam');
assert.notEqual(localRead, regular);
assert.equal(steam.read('steam', false, () => assert.fail('unused probe')), regular);
local.resolve('old plugin');
assert.equal(await localRead, undefined);
assert.equal(steam.pendingFor('steam'), regular);
verified.resolve('new plugin');
assert.equal(await regular, 'new plugin');
assert.equal(steam.current(regular), true);
steam.invalidate();
assert.equal(steam.current(regular), false, 'invalidate between resolution and UI write');

const changed = deferred<string>();
const reading = steam.read('steam', false, () => changed.promise);
steam.invalidate();
changed.reject(new Error('old install removed'));
assert.equal(await reading, undefined);
const toForce = deferred<string>();
const obsolete = steam.read('steam', false, () => toForce.promise);
const stronger = steam.read('steam', true);
toForce.resolve('before forced refresh');
assert.equal(await obsolete, undefined);
assert.equal(await stronger, 'new plugin');
await assert.rejects(steam.read('steam', false, async () => { throw new Error('disk error'); }), /disk error/);
assert.equal(steam.pendingFor('steam'), undefined);

const sessionState = { running: true, runtimeVersion: '1', playerId: '4' };
assert.ok(sameSnapshot(sessionState, { ...sessionState }));
for (const update of [{ running: false }, { runtimeVersion: '2' }, { playerId: '5' }]) {
  assert.ok(!sameSnapshot(sessionState, { ...sessionState, ...update }));
}
const room = {
  snapshot: { roomId: 7, players: [{ slot: 1, ready: true }, { slot: 2, ready: false }] },
  lastResult: { requestId: 'turn1', ok: true },
};
assert.ok(sameSnapshot(room, structuredClone(room)));
assert.ok(!sameSnapshot(room, null));
assert.ok(!sameSnapshot(room, { ...room, lastResult: { requestId: 'turn2', ok: true } }));
assert.ok(!sameSnapshot(room, { ...room, lastResult: { requestId: 'turn1', ok: false } }));
const otherRoom = structuredClone(room);
otherRoom.snapshot.players[1].ready = true;
assert.ok(!sameSnapshot(room, otherRoom));
const seats = structuredClone(room);
seats.snapshot.players.reverse();
assert.ok(!sameSnapshot(room, seats));
assert.ok(!sameSnapshot({ state: undefined }, { version: undefined }));

const page = Object.assign(new EventTarget(), { hidden: true });
function visible(show: boolean) {
  page.hidden = !show;
  page.dispatchEvent(new Event('visibilitychange'));
}
const reads: ReturnType<typeof deferred<string>>[] = [];
const shown: string[] = [];
let interval = 1200;
const settle = () => new Promise<void>((resolve) => setImmediate(resolve));
mock.timers.enable({ apis: ['setTimeout'] });
try {
  const poll = serialRefresh(async (current) => {
    const job = deferred<string>();
    reads.push(job);
    const value = await job.promise;
    if (current()) shown.push(value);
  }, () => interval, page);
  mock.timers.tick(60_000);
  assert.equal(reads.length, 0);
  visible(true);
  for (let i = 0; i < 20; i++) {
    visible(false);
    visible(true);
    poll.refresh();
  }
  mock.timers.tick(60_000);
  assert.equal(reads.length, 1, 'a slow request never overlaps a foreground refresh');
  reads[0].resolve('stale');
  await settle();
  assert.deepEqual(shown, []);
  assert.equal(reads.length, 2, 'only one trailing request');
  reads[1].resolve('active');
  await settle();
  mock.timers.tick(1199);
  assert.equal(reads.length, 2);
  mock.timers.tick(1);
  assert.equal(reads.length, 3);

  // The scheduled receipt may come due before OR after the old room query returns.
  poll.refresh(350);
  reads[2].resolve('before command');
  await settle();
  mock.timers.tick(349);
  assert.equal(reads.length, 3);
  mock.timers.tick(1);
  assert.equal(reads.length, 4);
  poll.refresh(350);
  mock.timers.tick(1200);
  assert.equal(reads.length, 4);
  reads[3].resolve('before second command');
  await settle();
  assert.equal(reads.length, 5);
  interval = 5000;
  reads[4].resolve('receipt');
  await settle();
  mock.timers.tick(4999);
  assert.equal(reads.length, 5, 'no second polling chain');
  mock.timers.tick(1);
  assert.equal(reads.length, 6);
  visible(false);
  reads[5].resolve('hidden');
  await settle();
  poll.refresh(350);
  mock.timers.tick(60_000);
  assert.equal(reads.length, 6);
  visible(true);
  assert.equal(reads.length, 7);
  poll.refresh(350);
  poll.stop();
  reads[6].resolve('after unmount');
  await settle();
  visible(false);
  visible(true);
  mock.timers.tick(60_000);
  assert.equal(reads.length, 7);
  assert.deepEqual(shown, ['active', 'receipt']);

  let sessions = 0;
  interval = 2000;
  const session = serialRefresh(async () => { sessions++; }, () => interval, page);
  await settle();
  mock.timers.tick(1999);
  assert.equal(sessions, 1);
  interval = 5000;
  mock.timers.tick(1);
  await settle();
  assert.equal(sessions, 2);
  for (let i = 0; i < 12; i++) {
    mock.timers.tick(5000);
    await settle();
  }
  assert.equal(sessions, 14, 'one stable minute adds twelve checks');
  visible(false);
  mock.timers.tick(60_000);
  assert.equal(sessions, 14);
  session.stop();
} finally {
  mock.timers.reset();
}

// Exercise the real controller without mounting the Tauri shell. The timer loop itself is tested above.
const controller = readFileSync(new URL('../xs/launcher/launchController.tsx', import.meta.url), 'utf8');
const body = controller.slice(controller.indexOf('const DISK_CACHE_TTL_MS'), controller.indexOf('export type LaunchController'));
const files: { installationId: string; forceRefresh?: boolean; launchOnly?: boolean; beforeLaunch?: boolean }[] = [];
let target = 'a';
let targetBusy = false;
let now = 0;
let session: { running: boolean; runtimeVersion?: string } | undefined = { running: false };
let sessionCalls = 0;
let actualSchedule = false;
let diskState = 'installed';
const delayedChecks: ReturnType<typeof deferred<{ state: string }>>[] = [];
const delayedSessions: ReturnType<typeof deferred<LauncherSession>>[] = [];
const delayedScans: ReturnType<typeof deferred<void>>[] = [];
const conflictChecks: ReturnType<typeof deferred<{ hasConflicts: boolean }>>[] = [];
let starts = 0;
let installs = 0;
let installFailure: Error | undefined;
let installResult: { state: string } | undefined;
let poll!: () => Promise<void>;
let delay!: () => number;
const slots: unknown[] = [];
let slot = 0;
const effects: (() => void)[] = [];
const hooks = {
  useCallback(fn: unknown, deps: unknown[]) {
    const index = slot++;
    const old = slots[index] as { deps: unknown[]; fn: unknown } | undefined;
    if (old && deps.every((v, i) => v === old.deps[i])) return old.fn;
    slots[index] = { deps, fn };
    return fn;
  },
  useState: (initial: unknown) => {
    const index = slot++;
    if (!(index in slots)) slots[index] = typeof initial === 'function' ? initial() : initial;
    return [slots[index], (next: unknown) => { slots[index] = typeof next === 'function' ? next(slots[index]) : next; }];
  },
  useRef: (initial: unknown) => slots[slot++] ??= { current: initial },
  useEffect: (run: () => (() => void) | void, deps: unknown[]) => {
    const index = slot++;
    const old = slots[index] as { deps: unknown[]; cleanup?: () => void } | undefined;
    if (old && deps.every((v, i) => v === old.deps[i])) return;
    effects.push(() => { old?.cleanup?.(); slots[index] = { deps, cleanup: run() }; });
  },
};
function unmount() {
  for (const state of slots) (state as { cleanup?: () => void } | undefined)?.cleanup?.();
  slots.length = 0;
}
const useLaunchState = runInNewContext(stripTypeScriptTypes(body.replace(/^export /gm, '')) + '\nuseLaunchState', {
  ...hooks, sameSnapshot, sharedCheck, document: page, Date: { now: () => now },
  useTranslation: () => ({ locale: 'en' }), isTauriRuntime: () => false,
  useExtensionTarget: () => ({ channel: 'STEAM_CN', busy: targetBusy, selected: target ? { id: target } : undefined,
    refresh: async () => delayedScans.shift()?.promise }),
  useWindowReturn: () => {},
  serialRefresh: (load: (current: () => boolean) => Promise<void>, interval: () => number, _page: unknown, initialDelay: number) => {
    if (actualSchedule) return serialRefresh(load, interval, page, initialDelay);
    poll = () => load(() => true);
    delay = interval;
    return { refresh() {}, stop() {} };
  },
  setTimeout: (callback: () => void) => callback(),
  setInterval: () => 1, clearInterval: () => {},
  invoke: async (name: string, args: typeof files[number]) => {
    if (name === 'launcher_check') { files.push(args); return delayedChecks.shift()?.promise ?? { state: diskState }; }
    if (name === 'launcher_start') { starts++; return { success: true }; }
    if (name === 'launcher_install') { installs++; if (installFailure) throw installFailure; return installResult ?? { state: 'installed' }; }
    if (name === 'launcher_inspect_conflicts') {
      const request = deferred<{ hasConflicts: boolean }>();
      conflictChecks.push(request);
      return request.promise;
    }
    if (name === 'launcher_session') {
      sessionCalls++;
      if (delayedSessions.length) return delayedSessions.shift()!.promise;
      if (!session) throw new Error('IPC unavailable');
      return session;
    }
    throw new Error(name);
  },
  LAUNCH_TIPS_EN: [''], readNativeIdentity: async () => null,
  profileRequests: { subscribeOwner: () => () => {}, subscribePrivate: () => () => {} },
  saysGameGone, isGameGone, isCoreConflict, errorText,
  adaptReady, bytesDone, installStep, skippedDisk, skippedStays, skippedTitle, missedUpdate, pausedUntil, explainPluginIssue: () => null, locationError: () => '', conflictIssue: () => ({}), launcherAction, shortFolderName: () => '', launchPhaseProgress: () => 0,
});
function render(active = true) {
  slot = 0;
  const view = useLaunchState(active);
  for (const effect of effects.splice(0)) effect();
  return view;
}
render();
await settle();
await render().refresh();
render();
await settle();
assert.equal(files[1].forceRefresh, true, 'manual refresh bypasses the warm disk cache');
target = 'b';
render();
await settle();
target = 'a';
render();
await settle();
assert.deepEqual(files.map(f => f.installationId), ['a', 'a', 'b'], 'a manual check does not permanently disable caching');
await render().recheck(true);
assert.equal(files.length, 4, 'actual file changes always recheck');
now += 30_000;
target = 'b';
render();
await settle();
assert.equal(files.length, 5, 'expired cache reads disk');
await render().launch('start');
assert.equal(files[5].launchOnly, true, 'direct Steam launch still inspects current files');
assert.equal(render().phase, 'waiting');
assert.equal(delay(), 2000, 'a slow startup keeps the short interval');
now += 59_999;
await poll();
assert.equal(delay(), 2000, 'give Steam time to show the edition picker and start');
now += 1;
await poll();
assert.equal(delay(), 5000, 'cancelling the picker cannot leave fast polling running forever');
now += 300_000;
session = { running: true };
await poll();
assert.equal(delay(), 2000, 'a late process resumes the short interval');
session = undefined;
await poll();
assert.equal(delay(), 2000, 'a failed read does not prove exit');
session = { running: false };
await poll();
assert.equal(delay(), 5000, 'exit after a confirmed running session ends fast polling');
await render().launch('start');
render();
now += 300_000;
session = { running: true };
await poll();
now += 59_999;
await poll();
assert.equal(delay(), 2000, 'the first late process gets its own full minute');
now += 1;
await poll();
assert.equal(delay(), 5000, 'repeated running snapshots do not renew the plugin deadline');
now += 3_600_000;
await poll();
assert.equal(delay(), 5000, 'a missing plugin does not keep fast polling for the entire match');
await render().launch('start');
render();
assert.equal(delay(), 2000, 'a new launch can wait for the plugin again');
session = { running: false };
await poll();
assert.equal(delay(), 5000, 'the startup loop also observes running sessions');
await render().launch('start');
render();
session = { running: true, runtimeVersion: '1' };
await poll();
assert.equal(render().phase, 'connected');
assert.equal(delay(), 5000, 'plugin connection ends fast polling');

// Use the real scheduler here, including the busy render that stops background checks.
mock.timers.enable({ apis: ['setTimeout'] });
try {
  actualSchedule = true;
  visible(true);
  target = 'fresh';
  render();
  await settle();
  async function completeLaunch(elapsed = 0) {
    sessionCalls = 0;
    const operation = render().launch('start');
    render();
    await operation;
    now += elapsed;
    render();
    await settle();
  }
  await completeLaunch(70);
  assert.equal(sessionCalls, 1, 'a successful connection is already a fresh process check');
  mock.timers.tick(4929);
  assert.equal(sessionCalls, 1);
  mock.timers.tick(1);
  await settle();
  assert.equal(sessionCalls, 2, 'the next interval starts when the process was observed');
  await completeLaunch();
  await render().refresh();
  render();
  await settle();
  assert.equal(sessionCalls, 2, 'manual refresh does not wait for the next process poll');
  await completeLaunch();
  visible(false);
  mock.timers.tick(8000);
  assert.equal(sessionCalls, 1, 'no polling while hidden');
  visible(true);
  await settle();
  assert.equal(sessionCalls, 2, 'returning to the foreground always checks immediately');

  session = { running: true };
  diskState = 'updateAvailable';
  await completeLaunch();
  assert.equal(sessionCalls, 1);
  now += 2000;
  mock.timers.tick(1999);
  assert.equal(sessionCalls, 1);
  mock.timers.tick(1);
  await settle();
  assert.equal(sessionCalls, 2, 'pending plugin connection still checks every two seconds');
  for (let seconds = 4; seconds <= 60; seconds += 2) {
    now += 2000;
    mock.timers.tick(2000);
    await settle();
  }
  assert.equal(sessionCalls, 31, 'an early process gets thirty fast checks after the startup probe');
  await render().refresh();
  render();
  await settle();
  assert.equal(sessionCalls, 32, 'manual refresh remains immediate after timeout');
  visible(false);
  visible(true);
  await settle();
  assert.equal(sessionCalls, 33, 'foreground return remains immediate after timeout');
  now += 5000;
  mock.timers.tick(4999);
  assert.equal(sessionCalls, 33, 'neither action renewed the fast window');
  mock.timers.tick(1);
  await settle();
  assert.equal(sessionCalls, 34, 'normal checks continue after timeout');
  diskState = 'installable';
  await completeLaunch();
  assert.equal(sessionCalls, 1);
  target = 'different';
  render();
  await settle();
  assert.equal(sessionCalls, 2, 'changing directory never reuses a previous process check');
  mock.timers.tick(5000);
  await settle();
  assert.equal(sessionCalls, 3, 'the old delayed timer is gone');
  session = undefined;
  await completeLaunch();
  assert.equal(sessionCalls, 15, 'inconclusive startup probes do not suppress a fresh poll');
  visible(false);
} finally {
  mock.timers.reset();
}

// A launch can be waiting on a check that a manual refresh or a plugin change has replaced.
actualSchedule = false;
diskState = 'installed';
session = { running: true, runtimeVersion: '1' };
for (const replacement of ['force', 'failure', 'plugin', 'pluginFailure', 'directory', 'steam']) {
  target = 'race-' + replacement;
  render();
  await settle();
  const slow = deferred<{ state: string }>();
  const newer = deferred<{ state: string }>();
  delayedChecks.push(slow, newer);
  const before = { starts, installs, checks: files.length };
  const direct = replacement === 'steam';
  const failed = replacement === 'failure' || replacement === 'pluginFailure';
  const old = direct ? undefined : render().recheck();
  const start = render().launch(direct ? 'start' : 'both');
  render();
  assert.equal(files.length, before.checks + 1, 'launch begins with only one disk check');
  if (direct) assert.equal(files.at(-1)?.launchOnly, true);
  if (replacement === 'directory') {
    target = 'other-game';
    render();
  } else if (replacement === 'plugin' || replacement === 'pluginFailure') {
    void render().recheck(true);
  } else {
    await render().refresh();
    render();
    assert.equal(files.at(-1)?.forceRefresh, true);
  }
  if (failed) newer.reject(new Error('replacement failed'));
  else newer.resolve({ state: direct ? 'updateAvailable' : 'installed' });
  await settle();
  const view = render();
  assert.equal(view.busy, false, replacement + ': no waiting on an obsolete read');
  if (failed) assert.match(view.activeError, /replacement failed/);
  if (direct) assert.equal(view.disk.state, 'updateAvailable', 'normal results replacing a Steam probe update disk state');
  assert.equal(starts, before.starts + Number(!failed && replacement !== 'directory'));
  slow.resolve({ state: 'installable' });
  await Promise.all([old, start]);
  // The page's own checks do not wait for the official service, so a launch that joined one asks once more.
  const asked = replacement === 'force';
  assert.equal(files.length, before.checks + 2 + Number(asked), 'the completed replacement is not repeated');
  if (asked) assert.equal(files.at(-1)?.beforeLaunch, true, replacement);
  assert.equal(installs, before.installs, 'late results cannot trigger an installation');
}
const failedProbe = deferred<{ state: string }>();
delayedChecks.push(failedProbe);
const failure = render().launch('start');
failedProbe.reject(new Error('probe failed'));
await failure;
await settle();
assert.match(render().activeError, /probe failed/, 'a failed direct probe still reports the error');

// An installation that fails while the game starts comes back as `skipped`: the game starts without the
// plugin and the page keeps the reason. Only what must stop the launch is still thrown.
const adaptedDisk = (state: string, status: string): { state: string } => Object.assign({ state }, { adaptation: { status, gameVersion: null, pausedModules: [] } });
const before = adaptedDisk('installable', 'ready');
const launchWith = async (id: string, look: { state: string }) => {
  target = id;
  render();
  await settle();
  const first = deferred<{ state: string }>();
  delayedChecks.push(first);
  first.resolve(look);
  const count = { starts, installs, checks: files.length };
  session = { running: true };
  await render().launch('both');
  delayedChecks.length = 0;
  return [installs - count.installs, starts - count.starts, files.length - count.checks];
};
diskState = 'installable';
for (const [code, look, after, shown] of [
  ['ADAPT_FAILED', before, adaptedDisk('incompatible', 'failed'), 'incompatible failed'],
  // Reported as failed this once, although the next check offers it again.
  ['ADAPT_INCOMPLETE', before, adaptedDisk('incompatible', 'failed'), 'installable ready'],
  ['REMOTE_CONTENT', { state: 'installable' }, { state: 'installable' }, 'installable undefined'],
  ['CONFLICT_CONFIRM_REQUIRED', before, before, 'installable ready'],
  ['ADAPT_MODIFIED', before, before, 'installable ready'],
] as [string, { state: string }, { state: string }, string][]) {
  installResult = Object.assign({}, after, { skipped: { code, message: 'why ' + code } });
  assert.deepEqual(await launchWith('skip-' + code, look), [1, 1, 1], code);
  const view = render();
  assert.equal(view.activeError, '', 'a launch that went ahead reports no failure');
  assert.equal(view.skipped?.code + ' ' + view.skipped?.message, `${code} why ${code}`);
  assert.equal(`${view.disk.state} ${view.disk.adaptation?.status}`, shown, code);
  assert.equal(view.missed, '', 'one reason is enough');
  assert.equal(view.conflict, code === 'CONFLICT_CONFIRM_REQUIRED');
  assert.equal(view.waitsForPlugin, view.conflict || code === 'ADAPT_MODIFIED', code);
  // The reason outlives the running game and the check after it. Trying again drops it.
  await poll();
  session = { running: false };
  await poll();
  await settle();
  assert.equal(render().skipped?.code, code);
  installResult = undefined;
  await launchWith(target, look);
  assert.equal(render().skipped, null, code);
}
// Installing by hand and moving to another folder drop it as well.
installResult = Object.assign({}, before, { skipped: { code: 'RUNTIME_PREFETCH', message: '' } });
await launchWith('skip-by-hand', before);
assert.equal(render().skipped?.code, 'RUNTIME_PREFETCH');
render().notePluginChange({ state: 'installed' });
assert.equal(render().skipped, null);
await launchWith('skip-moved', before);
assert.equal(render().skipped?.code, 'RUNTIME_PREFETCH');
target = 'elsewhere';
render();
await settle();
assert.equal(render().skipped, null);
target = 'skip-moved';
render();
await settle();
assert.equal(render().skipped, null, 'coming back does not bring it back');
installResult = undefined;
installFailure = new Error('install stopped');
assert.deepEqual(await launchWith('skip-thrown', before), [1, 0, 1]);
installFailure = undefined;
assert.match(render().activeError, /install stopped/);
assert.equal(render().skipped, null);

// The page stayed open while the game was updated. The launch notices and installs the plugin again;
// a launch without the plugin does not ask.
target = 'stayed-open';
diskState = 'installed';
session = { running: true };
render();
await settle();
assert.equal(render().disk.state, 'installed');
const quiet = { starts, installs, checks: files.length };
const lookedAhead = deferred<{ state: string }>();
delayedChecks.push(lookedAhead);
lookedAhead.resolve(before);
await render().launch('both');
assert.deepEqual([files.length, installs, starts], [quiet.checks + 1, quiet.installs + 1, quiet.starts + 1]);
assert.equal(files.at(-1)?.beforeLaunch, true, 'one check, which waits for the official service');
await render().launch('start');
assert.equal(files.at(-1)?.beforeLaunch, undefined);

// The game replaced its own files after a launch that was meant to bring the plugin. Say so while it
// runs, and read the disk again once it has quit.
target = 'updated-while-running';
diskState = 'resourceMissing';
render();
await settle();
session = { running: true };
await render().launch('start');
assert.equal(render().missed, '', 'the plugin was not wanted');
await render().launch('both');
assert.match(render().missed, /Reach the lobby/);
assert.equal(render().progressText, render().missed);
diskState = 'installable';
await render().recheck();
assert.match(render().missed, /Quit, then launch/);
const beforeQuit = files.length;
await poll();
assert.equal(files.length, beforeQuit, 'nothing is read while the game runs');
session = { running: false };
await poll();
await settle();
assert.equal(files.length, beforeQuit + 1, 'the disk is read once after the game quits');
assert.equal(render().missed, '');
await poll();
await settle();
assert.equal(files.length, beforeQuit + 1, 'and not again');
session = { running: true };
await poll();
assert.equal(render().missed, '', 'a later start from elsewhere is not the same session');
session = { running: true, runtimeVersion: '1' };

// Replacing the plugin invalidates both legs of a manual check, including a slow conflict scan.
target = 'changing-files';
diskState = 'installable';
render();
await settle();
render().noteConflict(true);
const obsoleteCheck = deferred<{ state: string }>();
delayedChecks.push(obsoleteCheck);
await render().refresh();
render();
assert.equal(render().rechecking, true);
assert.equal(conflictChecks.length, 1);
render().notePluginChange({ state: 'installed' });
assert.equal(render().rechecking, false, 'a successful installation releases the obsolete manual check');
assert.equal(render().conflict, false);

const scanning = deferred<void>();
const fresh = deferred<{ state: string }>();
delayedScans.push(scanning);
delayedChecks.push(fresh);
const manualScan = render().refresh();
render().notePluginChange({ state: 'installed' });
assert.equal(render().rechecking, true, 'pending target discovery still owns its button');
scanning.resolve();
await manualScan;
obsoleteCheck.reject(new Error('old installation'));
conflictChecks[0].resolve({ hasConflicts: false });
await settle();
assert.equal(render().rechecking, true, 'old completions cannot unlock a force check waiting to render');
fresh.resolve({ state: 'installed' });
await settle();
assert.equal(render().rechecking, false);
assert.equal(render().activeError, '');

const beforeFileChange = deferred<{ state: string }>();
delayedChecks.push(beforeFileChange);
await render().refresh();
render();
await render().recheck(true);
assert.equal(render().rechecking, false, 'a fresh disk read after a file change also releases obsolete work');
assert.equal(render().disk.state, 'installable');
beforeFileChange.resolve({ state: 'installed' });
await settle();
assert.equal(render().disk.state, 'installable');

// Target discovery can publish the new selection before its promise resolves, or in one render with it.
mock.timers.enable({ apis: ['setTimeout'] });
try {
  actualSchedule = true;
  visible(true);
  target = 'before-scan';
  render();
  await settle();
  for (const order of ['publish-first', 'batched']) {
    const scan = deferred<void>();
    delayedScans.push(scan);
    const before = { count: files.length, sessions: sessionCalls };
    const requested = render().refresh();
    targetBusy = true;
    render();
    targetBusy = false;
    target = order;
    if (order === 'publish-first') render();
    scan.resolve();
    await requested;
    render();
    await settle();
    assert.deepEqual(files.slice(before.count).map(f => [f.installationId, f.forceRefresh]), [[target, true]],
      order + ': the new folder needs only its requested force check');
    assert.equal(sessionCalls, before.sessions + 1, order + ': one process check for a change of folder');
    assert.equal(render().rechecking, false);
  }

  // While discovery is still busy a user can choose another channel. Its ordinary reads start right away.
  const pending = deferred<void>();
  const stale = deferred<{ state: string }>();
  delayedScans.push(pending);
  delayedChecks.push(stale);
  const manual = render().refresh();
  const sessionsBefore = sessionCalls;
  targetBusy = true;
  target = 'picked-manually';
  render();
  assert.equal(files.at(-1)?.installationId, target);
  assert.equal(files.at(-1)?.forceRefresh, false);
  assert.equal(sessionCalls, sessionsBefore + 1);
  render().notePluginChange({ state: 'installed' });
  assert.equal(render().rechecking, true);
  targetBusy = false;
  pending.resolve();
  await manual;
  render();
  await settle();
  assert.equal(files.at(-1)?.forceRefresh, true, 'explicit refresh remains effective');
  stale.resolve({ state: 'installed' });
  await settle();
  assert.equal(render().disk.state, 'installable');
  assert.equal(sessionCalls, sessionsBefore + 1);

  const roundTrip = deferred<void>();
  const beforeTrip = sessionCalls;
  delayedScans.push(roundTrip);
  const scanAgain = render().refresh();
  targetBusy = true;
  target = '';
  render();
  assert.equal(render().rechecking, true, 'briefly selecting an empty channel does not finish discovery');
  target = 'alternate-channel';
  render();
  target = 'picked-manually';
  targetBusy = false;
  render();
  roundTrip.resolve();
  await scanAgain;
  render();
  await settle();
  assert.equal(sessionCalls, beforeTrip + 2, 'going back to the original folder also starts its own process poll');
  assert.equal(files.at(-1)?.forceRefresh, true);

  target = '';
  render();
  await render().refresh();
  render();
  assert.equal(render().rechecking, false);
  target = 'found-later';
  render();
  assert.equal(files.at(-1)?.forceRefresh, false, 'an empty scan cannot force an unrelated later selection');

  // Use the dock's real click handler. A previously running game must not send the launcher to the tray.
  const key = readFileSync(new URL('../xs/launcher/LaunchKey.tsx', import.meta.url), 'utf8');
  const keyCode = key.slice(key.indexOf('function useLaunchKey('), key.indexOf('export function LaunchWords'));
  const clicks: string[] = [];
  const launchKey = runInNewContext(stripTypeScriptTypes(keyCode) + '\nuseLaunchKey', {
    useLaunch: render, useMods: () => ({ startGame: () => clicks.push('queue') }),
    invoke: async (name: string) => { clicks.push(name); },
  });
  diskState = 'installed';
  target = 'previously-running';
  session = { running: true, runtimeVersion: 'live' };
  render();
  await settle();
  launchKey().press();
  assert.deepEqual(clicks, ['hide_main_to_tray']);
  const earlier = deferred<LauncherSession>();
  delayedSessions.push(earlier);
  await render().refresh();
  render();
  await settle();
  assert.equal(launchKey().running, true, 'same-directory refresh keeps the current status while waiting');
  session = { running: false };
  target = 'another-folder';
  render();
  await settle();
  now += 3_600_000;
  const returned = deferred<LauncherSession>();
  delayedSessions.push(returned);
  const count = sessionCalls;
  target = 'previously-running';
  render();
  await settle();
  earlier.resolve({ running: true, runtimeVersion: 'obsolete' });
  await settle();
  assert.equal(render().action, 'checking', 'neither cached nor late running state controls the newly selected folder');
  assert.equal(render().session, undefined);
  launchKey().press();
  assert.deepEqual(clicks, ['hide_main_to_tray', 'queue']);
  returned.resolve({ running: false });
  await settle();
  assert.equal(render().action, 'start');
  assert.equal(sessionCalls, count + 1, 'returning to a game still takes only one process probe');

  target = '';
  render();
  const resumed = deferred<LauncherSession>();
  delayedSessions.push(resumed);
  target = 'previously-running';
  render();
  await settle();
  assert.equal(render().action, 'checking', 'visiting an empty channel must also invalidate the stopped state');
  resumed.resolve({ running: true });
  await settle();
  launchKey().press();
  assert.equal(clicks.at(-1), 'hide_main_to_tray', 'a new process reading restores the tray action');
  visible(false);
  now += 9999;
  const brief = deferred<LauncherSession>();
  delayedSessions.push(brief);
  visible(true);
  assert.equal(launchKey().running, true, 'briefly switching windows does not flash a pending button');
  brief.resolve({ running: true });
  await settle();
  render(false);
  now += 9999;
  const same = deferred<LauncherSession>();
  delayedSessions.push(same);
  render();
  assert.equal(launchKey().running, true, 'unchanged successful probes update the observation time');
  same.resolve({ running: true });
  await settle();

  const outstanding = deferred<LauncherSession>();
  const awake = deferred<LauncherSession>();
  delayedSessions.push(outstanding, awake);
  now += 5000;
  mock.timers.tick(5000);
  const beforeSleep = sessionCalls;
  visible(false);
  now += 3_600_000;
  visible(true);
  assert.equal(render().action, 'checking', 'a long pause invalidates even a probe that is still in flight');
  launchKey().press();
  assert.equal(clicks.at(-1), 'queue');
  assert.equal(sessionCalls, beforeSleep, 'no second probe while the old one is running');
  outstanding.resolve({ running: true });
  await settle();
  assert.equal(sessionCalls, beforeSleep + 1);
  assert.equal(render().action, 'checking', 'late pre-sleep state stays ignored');
  awake.resolve({ running: false });
  await settle();
  assert.equal(render().action, 'start');

  render(false);
  now += 10_000;
  const afterPause = deferred<LauncherSession>();
  delayedSessions.push(afterPause);
  render();
  assert.equal(render().action, 'checking', 'a route without a watcher cannot preserve stale stopped state');
  afterPause.resolve({ running: true });
  await settle();
  visible(false);
  now -= 1000;
  visible(true);
  assert.equal(render().action, 'checking', 'a wall clock rollback does not authorize stale process state');
  await settle();

  // Exercise the real queue decision, including a failure while a manual disk check is still pending.
  const mods = readFileSync(new URL('../xs/launcher/modsController.tsx', import.meta.url), 'utf8');
  const queueCode = mods.slice(mods.indexOf('  const changingFiles = Boolean(pendingKey)'), mods.indexOf('  const going = launch.busy'));
  let queued = false;
  const launched: string[] = [];
  const queue = runInNewContext(stripTypeScriptTypes('((launch, launchQueued) => {const {installationId, target} = launch;' +
    queueCode + 'return {startGame, launchQueued, changingFiles};})'), {
    pendingKey: '', switching: false, applying: false, ready: true, isTauriRuntime: () => true,
    notice: null, noticeWhenQueued: { current: null }, usesCore: false,
    useRef: () => ({ current: false }), useEffect: (run: () => void) => run(),
    setLaunchQueued: (value: boolean) => { queued = value; },
  });
  const control = runInNewContext(stripTypeScriptTypes(keyCode) + '\nuseLaunchKey', {
    useLaunch: render, useMods: () => queue({ ...render(), launch: (mode: string) => launched.push(mode) }, queued),
  });
  target = 'session-failure';
  const denied = deferred<LauncherSession>();
  delayedSessions.push(denied);
  render();
  await settle();
  control().press();
  assert.ok(queued, 'pressing while the initial process probe is pending remembers the click');
  const permission = { code: 'PERMISSION_DENIED', message: 'Cannot read process' };
  denied.reject(permission);
  await settle();
  assert.ok(control().checkFailed, 'process errors offer the existing retry action');
  assert.equal(queued, false, 'a failed process probe cancels the queued launch');
  assert.match(render().checkProblem, /Cannot read process/);

  const retryProbe = deferred<LauncherSession>();
  const retryDisk = deferred<{ state: string }>();
  delayedSessions.push(retryProbe);
  delayedChecks.push(retryDisk);
  control().press();
  assert.equal(queued, false, 'the first click after a failure requests a check, not a launch');
  assert.equal(render().rechecking, true);
  await render().refresh();
  render();
  control().press();
  assert.ok(queued);
  retryProbe.reject(permission);
  await settle();
  assert.ok(control().checkFailed);
  assert.equal(queued, false, 'a slow disk read cannot keep a failed launch queued');
  retryDisk.resolve({ state: 'installed' });
  await settle();
  assert.match(render().checkProblem, /Cannot read process/, 'disk success does not erase the process error');
  session = { running: false };
  mock.timers.tick(5000);
  await settle();
  control();
  assert.equal(render().checkProblem, '');
  assert.deepEqual(launched, [], 'automatic recovery is not another click');

  const diskFailure = deferred<{ state: string }>();
  const processFailure = deferred<LauncherSession>();
  delayedChecks.push(diskFailure);
  delayedSessions.push(processFailure);
  await render().refresh();
  render();
  diskFailure.reject(new Error('Cannot read game files'));
  processFailure.reject(permission);
  await settle();
  mock.timers.tick(5000);
  await settle();
  assert.match(render().checkProblem, /Cannot read game files/, 'process recovery cannot clear disk errors');
  const staleFailure = deferred<LauncherSession>();
  delayedSessions.push(staleFailure);
  mock.timers.tick(5000);
  const afterSwitch = deferred<LauncherSession>();
  delayedSessions.push(afterSwitch);
  target = 'clean-session';
  render();
  staleFailure.reject({ code: 'GAME_NOT_FOUND' });
  await settle();
  assert.equal(render().checkProblem, '', 'an obsolete process error cannot poison another directory');
  control().press();
  assert.ok(queued);
  afterSwitch.resolve({ running: false });
  await settle();
  control();
  assert.deepEqual(launched, ['start'], 'an uninterrupted probe still launches once');
  visible(false);
} finally {
  mock.timers.reset();
}

// Run the diagnostic page's actual hooks with the same visibility and timer events as the launcher.
unmount();
const diagnostics = readFileSync(new URL('../xs/launcher/DiagnosticsPage.tsx', import.meta.url), 'utf8');
const onReturn = readFileSync(new URL('../xs/launcher/useWindowReturn.ts', import.meta.url), 'utf8');
const diagnosticBody = diagnostics.slice(diagnostics.indexOf('  const launch = useLaunch();'), diagnostics.indexOf('  const checkWords ='));
const events = new EventTarget();
const readsByName = new Map<string, ReturnType<typeof deferred<unknown>>[]>();
function requests(name: string) {
  if (!readsByName.has(name)) readsByName.set(name, []);
  return readsByName.get(name)!;
}
const processes = requests('get_extension_runtime_state');
const connections = requests('get_runtime_sessions');
const inventory = requests('get_extension_inventory');
const selected = { id: 'one', platform: 'STEAM_CN', executable_path: 'D:/one/game.exe' };
const context = {
  ...hooks, window: events, document: page, Date: { now: () => now }, sameSnapshot, selectedRuntimeSessions,
  serialRefresh: (load: Parameters<typeof serialRefresh>[0], interval: number) => serialRefresh(load, interval, page),
  useMods: () => ({}), useWatchGame() {}, useNoticeScope() {},
  useLaunch: () => ({ target: { selected: { ...selected } }, zh: false, refresh: async () => {}, recheck: async () => {} }),
  isTauriRuntime: () => true, errorText: String, CORE_KEY: 'core',
  invoke(name: string, args: { installationId: string }) {
    if (args) assert.equal(args.installationId, selected.id);
    const request = deferred<unknown>();
    requests(name).push(request);
    return request.promise;
  },
};
const runDiagnostics = runInNewContext(stripTypeScriptTypes(onReturn.slice(onReturn.indexOf('function useWindowReturn')) +
  '\n() => {' + diagnosticBody + 'return { current, connected, recheck, checking, files, inventoryError }; }'), context);
function inspect() {
  slot = 0;
  const view = runDiagnostics();
  for (const effect of effects.splice(0)) effect();
  return view;
}
async function finishLive(index: number, version = 'one', pid = 42) {
  const session = { platformId: selected.platform, connectionState: 'CONNECTED', executablePath: selected.executable_path, runtimeVersion: version };
  connections[index].resolve([
    { ...session, lastSeenAt: index, get matchContext() { throw new Error('do not compare match data'); } },
    { ...session, executablePath: 'another-game.exe', runtimeVersion: String(index) },
  ]);
  processes[index].resolve({ processIds: [pid], bepInExFilesDetected: true });
  await settle();
  return inspect();
}
mock.timers.enable({ apis: ['setTimeout'] });
try {
  visible(false);
  inspect();
  inventory[0].resolve({});
  await settle();
  mock.timers.tick(60_000);
  assert.equal(processes.length, 0, 'a hidden diagnostics page never starts process scans');
  visible(true);
  events.dispatchEvent(new Event('focus'));
  const initial = await finishLive(0);
  assert.ok(initial.connected);
  assert.equal(processes.length, 1, 'foreground and focus share one scan');
  mock.timers.tick(3000);
  const stable = await finishLive(1);
  assert.equal(stable.current, initial.current, 'heartbeats and other installations do not redraw diagnostics');
  const manual = inspect().recheck();
  assert.equal(processes.length, 3, 'manual diagnostics starts a new process scan immediately');
  now += 5000;
  events.dispatchEvent(new Event('focus'));
  assert.equal(inventory.length, 2, 'focus and a pending manual check share the same inventory read');
  inventory[1].resolve({});
  mock.timers.tick(60_000);
  assert.equal(processes.length, 3, 'slow scans do not overlap');
  const updated = await finishLive(2, 'two');
  await manual;
  assert.notEqual(updated.current, initial.current, 'a new plugin version updates the view');
  visible(false);
  mock.timers.tick(60_000);
  assert.equal(processes.length, 3);
  now += 60_000;
  visible(true);
  inventory[2].reject('old folder');
  await settle();
  assert.equal(inspect().inventoryError, 'old folder');
  selected.id = 'two';
  selected.executable_path = 'D:/two/game.exe';
  assert.equal(inspect().current, null);
  assert.equal(inspect().inventoryError, '', 'the previous directory error disappears immediately');
  const other = await finishLive(4, 'two', 99);
  assert.equal((await finishLive(3)).current, other.current, 'a late scan cannot write across installations');
  mock.timers.tick(3000);
  processes[5].reject('offline');
  connections[5].resolve([]);
  await settle();
  assert.equal(inspect().current.error, 'offline');
  now += 1000;
  events.dispatchEvent(new Event('focus'));
  assert.equal(processes.length, 7, 'focus without a visibility change also checks immediately');
  const recovered = await finishLive(6);
  assert.equal(recovered.current.error, '');
  events.dispatchEvent(new Event('focus'));
  assert.equal(processes.length, 7, 'no repeat scan for an immediate focus event');
  const previousFolder = inspect().recheck();
  const slowInventory = inventory.at(-1)!;
  assert.ok(inspect().checking);
  selected.id = 'three';
  selected.executable_path = 'D:/three/game.exe';
  inspect();
  assert.ok(!inspect().checking, 'a pending file scan in the previous directory does not block the new one');
  const newFolder = inspect().recheck();
  assert.ok(inspect().checking);
  slowInventory.resolve({});
  await previousFolder;
  assert.ok(inspect().checking, 'an old result cannot finish the current manual check');
  inventory.at(-1)!.resolve({});
  await newFolder;
  assert.ok(!inspect().checking);
  const lastProbe = processes.length;
  unmount();
  events.dispatchEvent(new Event('focus'));
  mock.timers.tick(60_000);
  assert.equal(processes.length, lastProbe, 'no scans after leaving');
  visible(false);
  assert.equal(processes.length, connections.length);
} finally {
  mock.timers.reset();
}
console.log('PASS shared launch checks, target changes, serial polling, room receipts and diagnostics');
