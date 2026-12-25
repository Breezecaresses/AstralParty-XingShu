import assert from 'node:assert/strict';
import {
  AppUpdateController,
  UPDATE_PREF_KEYS,
  type AppUpdateCheckResult,
  type UpdateStorageLike,
  type UpdateProgress,
  type UpdateTimerApi,
} from '../shared/appUpdateCore.ts';

class MemoryStorage implements UpdateStorageLike {
  readonly data = new Map<string, string>();
  getItem(key: string): string | null {
    return this.data.has(key) ? (this.data.get(key) ?? null) : null;
  }
  setItem(key: string, value: string): void {
    this.data.set(key, value);
  }
}

class FakeTimers implements UpdateTimerApi {
  private nextId = 1;
  readonly timeouts = new Map<number, { fn: () => void; ms: number }>();
  readonly intervals = new Map<number, { fn: () => void; ms: number }>();

  setTimeout(fn: () => void, ms: number): number {
    const id = this.nextId++;
    this.timeouts.set(id, { fn, ms });
    return id;
  }
  clearTimeout(id: unknown): void {
    this.timeouts.delete(Number(id));
  }
  setInterval(fn: () => void, ms: number): number {
    const id = this.nextId++;
    this.intervals.set(id, { fn, ms });
    return id;
  }
  clearInterval(id: unknown): void {
    this.intervals.delete(Number(id));
  }
  fireTimeouts(): void {
    const entries = [...this.timeouts.entries()];
    this.timeouts.clear();
    for (const [, entry] of entries) entry.fn();
  }
  fireIntervals(): void {
    for (const entry of [...this.intervals.values()]) entry.fn();
  }
}

async function flushMicrotasks(): Promise<void> {
  for (let i = 0; i < 8; i++) await Promise.resolve();
}

function makeReleaseResult(sequence: number, canApply = true): AppUpdateCheckResult {
  return {
    available: true,
    channel: 'stable',
    installationId: 'installed-a',
    currentVersion: '0.1.4',
    canApply,
    release: {
      version: `0.1.${sequence}`,
      sequence,
      notes: 'fix & polish',
      desktop: { size: 10_485_760 },
      android: { versionCode: sequence },
    },
    releaseUrl: 'https://github.com/example/releases',
    downloadSource: 'GitHub',
    message: `发现新版本 0.1.${sequence}`,
  };
}

async function runTests(): Promise<void> {
  // 1. Default preferences and persistence across restarts.
  const storage = new MemoryStorage();
  const timers = new FakeTimers();
  const calls: Array<{ command: string; args?: Record<string, unknown> }> = [];
  let checkResponse: AppUpdateCheckResult = {
    available: false,
    currentVersion: '0.1.4',
    canApply: true,
    release: null,
    releaseUrl: 'https://github.com/example/releases',
    message: '已是最新版本',
  };

  const controller = new AppUpdateController({
    storage,
    timers,
    now: () => 1_700_000_000_000,
    isDesktopRuntime: () => true,
    invoke: async <T>(command: string, args?: Record<string, unknown>): Promise<T> => {
      calls.push({ command, args });
      if (command === 'get_app_build') return { version: '0.1.4' } as T;
      if (command === 'check_app_update') return checkResponse as T;
      if (command === 'prepare_app_update') {
        return makeReleaseResult(Number(args?.sequence ?? 5)) as T;
      }
      throw new Error(`unexpected command ${command}`);
    },
  });

  assert.deepEqual(controller.getSnapshot().prefs, {
    autoCheck: true,
    includePreview: true,
    autoDownload: false,
    autoInstall: false,
    autoInstallPreview: false,
  });

  const stop = controller.startBackgroundSync();
  await flushMicrotasks();
  assert.equal(controller.getSnapshot().buildVersion, '0.1.4');
  assert.equal(timers.timeouts.size, 1);
  assert.equal(timers.intervals.size, 1);

  // Trigger startup check -> finds v0.1.5 -> opens modal once for seq 5.
  checkResponse = makeReleaseResult(5, true);
  timers.fireTimeouts();
  await flushMicrotasks();
  assert.equal(controller.getSnapshot().modalOpen, true);
  assert.equal(controller.getSnapshot().autoPromptedSequence, 5);
  assert.equal(controller.getSnapshot().phase, 'idle');
  assert.equal(calls.find(c => c.command === 'check_app_update')?.args?.preview, true);

  // Dismiss modal and simulate 30-min periodic tick for same sequence -> does not reopen modal.
  controller.closeModal();
  assert.equal(controller.getSnapshot().modalOpen, false);
  timers.fireIntervals();
  await flushMicrotasks();
  assert.equal(controller.getSnapshot().modalOpen, false);

  // 2. Enabling autoDownload while applicable release is present downloads immediately without restarting.
  controller.setPreference('autoDownload', true);
  await flushMicrotasks();
  assert.equal(storage.getItem(UPDATE_PREF_KEYS.autoDownload), 'true');
  assert.equal(controller.getSnapshot().phase, 'ready');
  assert.equal(controller.getSnapshot().preparedSequence, 5);
  assert.equal(calls.some(c => c.command === 'apply_app_update'), false);

  // 3. Switching preview preference resets stale ready state and re-checks with preview=false.
  controller.setPreference('includePreview', false);
  assert.equal(storage.getItem(UPDATE_PREF_KEYS.includePreview), 'false');
  await flushMicrotasks();
  const checkCalls = calls.filter(c => c.command === 'check_app_update');
  assert.equal(checkCalls[checkCalls.length - 1]?.args?.preview, false);

  // 4. Disabling autoCheck stops background timers and does not check automatically.
  const countBeforeDisable = calls.filter(c => c.command === 'check_app_update').length;
  controller.setPreference('autoCheck', false);
  assert.equal(storage.getItem(UPDATE_PREF_KEYS.autoCheck), 'false');
  assert.equal(timers.timeouts.size, 0);
  assert.equal(timers.intervals.size, 0);
  assert.equal(calls.filter(c => c.command === 'check_app_update').length, countBeforeDisable);

  // Reloading a second controller inherits saved preferences and stays quiet on startup.
  const timers2 = new FakeTimers();
  const calls2: string[] = [];
  const reloaded = new AppUpdateController({
    storage,
    timers: timers2,
    isDesktopRuntime: () => true,
    invoke: async <T>(command: string): Promise<T> => {
      calls2.push(command);
      return (command === 'get_app_build' ? { version: '0.1.4' } : checkResponse) as T;
    },
  });
  assert.deepEqual(reloaded.getSnapshot().prefs, {
    autoCheck: false,
    includePreview: false,
    autoDownload: true,
    autoInstall: false,
    autoInstallPreview: false,
  });
  const stop2 = reloaded.startBackgroundSync();
  await flushMicrotasks();
  assert.equal(timers2.timeouts.size, 0);
  assert.equal(timers2.intervals.size, 0);
  assert.equal(calls2.includes('check_app_update'), false);

  // Re-enabling autoCheck restarts periodic sync and runs an immediate check.
  reloaded.setPreference('autoCheck', true);
  await flushMicrotasks();
  assert.equal(timers2.intervals.size, 1);
  assert.equal(calls2.includes('check_app_update'), true);

  // 5. Silent network errors stay out of the blocking error banner, while manual check reports them.
  const errController = new AppUpdateController({
    storage: new MemoryStorage(),
    timers: new FakeTimers(),
    isDesktopRuntime: () => true,
    invoke: async () => {
      throw new Error('network timeout');
    },
  });
  await errController.checkForUpdates({ silent: true });
  assert.equal(errController.getSnapshot().error, '');
  assert.equal(errController.getSnapshot().lastAutoError, 'network timeout');
  await errController.checkForUpdates({ silent: false });
  assert.equal(errController.getSnapshot().error, 'network timeout');

  stop();
  stop2();
  console.log('PASS: desktop auto-update preferences, scheduling, auto-download, and error isolation verified');
}

// The timer, Tauri IPC and local storage are isolated. No installed Hub or game is touched.
function setupAuto(storage = new MemoryStorage(), withProgress = false) {
  const timers = new FakeTimers();
  const calls: string[] = [];
  const applies: unknown[] = [];
  const checks: unknown[] = [];
  const preparations: (Record<string, unknown> | undefined)[] = [];
  const listeners: ((data: UpdateProgress) => void)[] = [];
  const fixture = {
    check: makeReleaseResult(12),
    stable: undefined as AppUpdateCheckResult | undefined,
    prepare: async () => makeReleaseResult(12),
    idle: async () => true,
    apply: async () => {},
    desktop: true,
    safe: true,
    now: 10000,
  };
  const controller = new AppUpdateController({
    storage, timers, isDesktopRuntime: () => fixture.desktop,
    canInterrupt: () => fixture.safe, now: () => fixture.now,
    progressChannel: withProgress ? receive => { listeners.push(receive); return {}; } : undefined,
    invoke: async <T>(command: string, args?: Record<string, unknown>): Promise<T> => {
      calls.push(command);
      if (command === 'get_app_build') return { version: '0.1.4' } as T;
      if (command === 'check_app_update') {
        checks.push(args?.preview);
        return (args?.preview === false && fixture.stable ? fixture.stable : fixture.check) as T;
      }
      if (command === 'prepare_app_update') {
        preparations.push(args);
        return await fixture.prepare() as T;
      }
      if (command === 'app_update_idle') return await fixture.idle() as T;
      if (command === 'apply_app_update') {
        applies.push(args?.onExit ? 'exit' : args?.automatic);
        return await fixture.apply() as T;
      }
      throw new Error(command);
    },
  });
  const tick = async (count = 1) => {
    for (let i = 0; i < count; i++) {
      timers.fireTimeouts();
      await flushMicrotasks();
    }
  };
  const start = async () => {
    controller.setPreference('autoInstall', true);
    const stop = controller.startBackgroundSync();
    await tick();
    return stop;
  };
  return { controller, fixture, calls, applies, checks, preparations, listeners, timers, storage, tick, start };
}

async function testAutomaticInstall(): Promise<void> {
  const a = setupAuto();
  const stop = await a.start();
  assert.equal(a.storage.getItem(UPDATE_PREF_KEYS.autoInstall), 'true');
  assert.equal(a.controller.getSnapshot().prefs.autoDownload, true);
  assert.equal(a.controller.getSnapshot().autoRestart, 10);
  assert.equal(a.controller.getSnapshot().modalOpen, true);
  await a.tick(9);
  assert.equal(a.controller.getSnapshot().autoRestart, 1);
  assert.deepEqual(a.applies, []);
  a.timers.fireIntervals();
  assert.equal(a.calls.filter(c => c === 'check_app_update').length, 1);
  await a.tick();
  assert.deepEqual(a.applies, [true]);
  assert.equal(a.controller.getSnapshot().phase, 'applying');
  await a.controller.applyUpdate();
  assert.equal(a.applies.length, 1);
  stop();

  // An old build coming back after a rollback cannot re-apply the same version in a loop.
  const rollback = setupAuto(a.storage);
  assert.ok(rollback.controller.getSnapshot().prefs.autoInstall);
  await rollback.start();
  await rollback.tick(12);
  assert.equal(rollback.controller.getSnapshot().autoRestart, null);
  assert.deepEqual(rollback.applies, []);
  assert.ok(!rollback.calls.includes('prepare_app_update'));
  assert.ok(rollback.controller.getSnapshot().error);

  // The same WebView profile can contain an installed Hub and several portable copies.
  const second = setupAuto(a.storage);
  second.fixture.check.installationId = 'portable-b';
  second.fixture.prepare = async () => second.fixture.check;
  await second.start();
  await second.tick(10);
  assert.deepEqual(second.applies, [true]);
  assert.equal(a.storage.getItem('xingshu.update.lastAutoAttempt.installed-a'), '12');
  assert.equal(a.storage.getItem('xingshu.update.lastAutoAttempt.portable-b'), '12');
  assert.equal(a.storage.getItem('xingshu.update.lastAutoAttempt'), null);
  const legacy = new MemoryStorage();
  legacy.setItem('xingshu.update.lastAutoAttempt', '12');
  const unscoped = setupAuto(legacy);
  await unscoped.start();
  await unscoped.tick(10);
  assert.deepEqual(unscoped.applies, [true]);
  const moved = setupAuto();
  moved.fixture.prepare = async () => ({ ...makeReleaseResult(12), installationId: 'other' });
  await moved.start();
  await moved.tick(10);
  assert.deepEqual(moved.applies, []);
  const unidentified = setupAuto();
  unidentified.fixture.check.installationId = null;
  await unidentified.start();
  await unidentified.tick(10);
  assert.deepEqual(unidentified.applies, []);

  const waiting = setupAuto();
  waiting.fixture.idle = async () => false;
  await waiting.start();
  assert.equal(waiting.controller.getSnapshot().autoRestart, 'waiting');
  assert.equal([...waiting.timers.timeouts.values()][0].ms, 30000);
  assert.equal(waiting.controller.getSnapshot().modalOpen, false);
  waiting.fixture.idle = async () => true;
  await waiting.tick();
  assert.equal(waiting.controller.getSnapshot().autoRestart, 10);
  waiting.fixture.idle = async () => false;
  await waiting.tick(10);
  assert.equal(waiting.controller.getSnapshot().autoRestart, 'waiting');
  assert.deepEqual(waiting.applies, []);
  waiting.fixture.idle = async () => true;
  await waiting.tick(11);
  assert.deepEqual(waiting.applies, [true]);

  const deferred = setupAuto();
  await deferred.start();
  deferred.controller.closeModal();
  deferred.timers.fireIntervals();
  await flushMicrotasks();
  await deferred.tick(12);
  assert.equal(deferred.controller.getSnapshot().phase, 'ready');
  assert.deepEqual(deferred.applies, []);
  await deferred.controller.applyUpdate();
  assert.deepEqual(deferred.applies, [false]);

  for (const key of ['autoCheck', 'autoDownload', 'autoInstall'] as const) {
    const x = setupAuto();
    await x.start();
    x.controller.setPreference(key, false);
    await x.tick(12);
    assert.deepEqual(x.applies, []);
    assert.equal(x.controller.getSnapshot().prefs.autoInstall, false);
  }

  const pending = setupAuto();
  let resolve!: (idle: boolean) => void;
  pending.fixture.idle = () => new Promise(done => { resolve = done; });
  const unsubscribe = await pending.start();
  unsubscribe();
  resolve(true);
  await flushMicrotasks();
  assert.equal(pending.timers.timeouts.size, 0);
  assert.equal(pending.controller.getSnapshot().autoRestart, null);

  const download = setupAuto();
  let finish!: (data: AppUpdateCheckResult) => void;
  download.fixture.prepare = () => new Promise(done => { finish = done; });
  await download.start();
  download.controller.dismissBanner();
  finish(makeReleaseResult(12));
  await flushMicrotasks();
  await download.tick(10);
  assert.equal(download.controller.getSnapshot().phase, 'ready');
  assert.deepEqual(download.applies, []);

  for (const kind of ['web', 'blocked', 'warning', 'changed', 'failed', 'idleError']) {
    const x = setupAuto();
    if (kind === 'web') x.fixture.desktop = false;
    if (kind === 'blocked') x.fixture.check.canApply = false;
    if (kind === 'warning') x.fixture.check.checkWarning = 'incomplete';
    if (kind === 'changed') x.fixture.prepare = async () => makeReleaseResult(13);
    if (kind === 'failed') x.fixture.prepare = async () => { throw new Error('signature error'); };
    if (kind === 'idleError') x.fixture.idle = async () => { throw new Error('status unknown'); };
    await x.start();
    await x.tick(12);
    assert.deepEqual(x.applies, [], kind);
    if (kind === 'web') assert.equal(x.calls.length, 0);
    if (kind === 'warning' || kind === 'blocked') assert.ok(!x.calls.includes('prepare_app_update'));
    if (kind === 'idleError') assert.equal(x.controller.getSnapshot().error, 'status unknown');
  }

  // Cancellation during the last process check must win over the late IPC reply.
  const finalCheck = setupAuto();
  await finalCheck.start();
  let confirm!: (value: boolean) => void;
  finalCheck.fixture.idle = () => new Promise(done => { confirm = done; });
  await finalCheck.tick(10);
  finalCheck.controller.closeModal();
  confirm(true);
  await flushMicrotasks();
  assert.deepEqual(finalCheck.applies, []);

  // A new release channel invalidates the previous countdown and prepared package.
  const channel = setupAuto();
  await channel.start();
  channel.fixture.check = { ...makeReleaseResult(12), available: false, release: null };
  channel.controller.setPreference('includePreview', false);
  await flushMicrotasks();
  await channel.tick(12);
  assert.equal(channel.controller.getSnapshot().preparedSequence, null);
  assert.deepEqual(channel.applies, []);

  // Manual installation during the countdown takes over without a second apply.
  const manual = setupAuto();
  await manual.start();
  await Promise.all([manual.controller.applyUpdate(), manual.controller.applyUpdate()]);
  await manual.tick(12);
  assert.deepEqual(manual.applies, [false]);

  const failed = setupAuto();
  failed.fixture.apply = async () => { throw new Error('busy'); };
  await failed.start();
  await failed.tick(10);
  assert.equal(failed.controller.getSnapshot().phase, 'ready');
  assert.equal(failed.controller.getSnapshot().error, 'busy');
  failed.timers.fireIntervals();
  await flushMicrotasks();
  await failed.tick(12);
  assert.deepEqual(failed.applies, [true]);
}

async function testUpdateSafeguards(): Promise<void> {
  const busy = setupAuto();
  busy.fixture.apply = async () => { throw { code: 'UPDATE_BUSY', message: 'locked' }; };
  await busy.start();
  await busy.tick(10);
  assert.equal([...busy.timers.timeouts.values()][0].ms, 60000);
  await busy.tick(11);
  assert.equal([...busy.timers.timeouts.values()][0].ms, 120000);
  await busy.tick(11);
  assert.equal(busy.timers.timeouts.size, 0);
  assert.equal(busy.applies.length, 3);
  const retry = setupAuto(busy.storage);
  await retry.start();
  await retry.tick(10);
  assert.deepEqual(retry.applies, [true]);

  const stale = setupAuto();
  stale.fixture.apply = async () => { throw { code: 'UPDATE_STALE', message: 'withdrawn' }; };
  await stale.start();
  await stale.tick(10);
  assert.equal(stale.controller.getSnapshot().preparedSequence, null);
  assert.equal(stale.controller.getSnapshot().result, null);
  assert.equal(stale.controller.getSnapshot().phase, 'idle');
  assert.equal(stale.controller.getSnapshot().error, 'withdrawn');
  await stale.controller.applyUpdate();
  assert.equal(stale.applies.length, 1);

  for (const channel of ['preview', 'unknown'] as const) {
    const x = setupAuto();
    x.fixture.check.channel = channel;
    x.fixture.prepare = async () => x.fixture.check;
    await x.start();
    await x.tick(12);
    assert.deepEqual(x.applies, []);
    assert.equal(x.controller.getSnapshot().modalOpen, true);
    x.controller.setPreference('autoInstallPreview', true);
    await flushMicrotasks();
    await x.tick(10);
    assert.deepEqual(x.applies, channel === 'preview' ? [true] : []);
  }

  const split = setupAuto();
  split.fixture.check = { ...makeReleaseResult(12), channel: 'preview' };
  split.fixture.stable = makeReleaseResult(11);
  split.fixture.prepare = async () => makeReleaseResult(11);
  await split.start();
  assert.deepEqual(split.checks, [true, false]);
  assert.deepEqual(split.preparations, [{ preview: false, sequence: 11 }]);
  assert.equal(split.controller.getSnapshot().previewNotice, '0.1.12');
  assert.equal(split.controller.getSnapshot().preparedSequence, 11);
  await split.tick(10);
  assert.deepEqual(split.applies, [true]);

  const previewOnly = setupAuto();
  previewOnly.fixture.check.channel = 'preview';
  previewOnly.fixture.stable = { ...makeReleaseResult(10), available: false };
  await previewOnly.start();
  await previewOnly.tick(12);
  assert.equal(previewOnly.controller.getSnapshot().result?.channel, 'preview');
  assert.deepEqual(previewOnly.preparations, []);
  assert.deepEqual(previewOnly.applies, []);

  const legacy = setupAuto();
  legacy.fixture.prepare = async () => ({ ...makeReleaseResult(12), legacyStartup: true });
  await legacy.start();
  legacy.controller.toggleInstallOnExit();
  assert.equal(legacy.controller.getSnapshot().installOnExit, false);
  await legacy.tick(10);
  assert.deepEqual(legacy.applies, [true]);

  const editing = setupAuto();
  editing.fixture.safe = false;
  await editing.start();
  assert.equal(editing.controller.getSnapshot().autoRestart, 'waiting');
  editing.fixture.safe = true;
  await editing.tick(10);
  assert.equal(editing.controller.getSnapshot().autoRestart, 1);
  editing.fixture.now += 600000;
  await editing.tick();
  assert.equal(editing.controller.getSnapshot().autoRestart, 'waiting');
  await editing.tick();
  assert.equal(editing.controller.getSnapshot().autoRestart, 10);
  editing.fixture.safe = false;
  await editing.tick(12);
  assert.deepEqual(editing.applies, []);

  const onExit = setupAuto();
  await onExit.start();
  onExit.controller.toggleInstallOnExit();
  onExit.timers.fireIntervals();
  onExit.controller.openModal();
  onExit.controller.closeModal();
  await onExit.tick(12);
  assert.equal(onExit.calls.filter(c => c === 'check_app_update').length, 1);
  assert.deepEqual(onExit.applies, []);
  assert.equal(onExit.controller.getSnapshot().installOnExit, true);
  await onExit.controller.applyUpdate(false, true);
  assert.deepEqual(onExit.applies, ['exit']);

  const unsaved = setupAuto();
  await unsaved.start();
  unsaved.controller.toggleInstallOnExit();
  unsaved.fixture.safe = false;
  await unsaved.controller.applyUpdate(false, true);
  assert.equal(unsaved.controller.getSnapshot().phase, 'ready');
  assert.ok(unsaved.controller.getSnapshot().error);
  assert.deepEqual(unsaved.applies, []);

  const delayed = setupAuto();
  await delayed.start();
  delayed.fixture.idle = async () => { delayed.fixture.now += 60000; return true; };
  await delayed.tick(10);
  assert.equal(delayed.controller.getSnapshot().autoRestart, 'waiting');
  assert.deepEqual(delayed.applies, []);

  const canceled = setupAuto();
  await canceled.start();
  canceled.controller.toggleInstallOnExit();
  canceled.controller.toggleInstallOnExit();
  await canceled.controller.applyUpdate(false, true);
  await canceled.tick(12);
  assert.deepEqual(canceled.applies, []);
}

async function testPreparedUpdates(): Promise<void> {
  const x = setupAuto(new MemoryStorage(), true);
  x.fixture.check.channel = 'preview';
  x.fixture.stable = makeReleaseResult(11);
  let finish!: (data: AppUpdateCheckResult) => void;
  x.fixture.prepare = () => new Promise(resolve => { finish = resolve; });
  await x.start();
  assert.equal(x.controller.getSnapshot().phase, 'downloading');
  const message = { downloaded: 200, total: 1000, bytesPerSecond: 100, verifying: false };
  x.listeners[0](message);
  x.listeners[0]({ ...message, downloaded: 1001 });
  assert.equal(x.controller.getSnapshot().progress?.downloaded, 200);
  x.controller.setPreference('autoInstall', false);
  assert.equal(x.controller.getSnapshot().result?.release?.sequence, 11);
  x.listeners[0]({ ...message, downloaded: 1000, verifying: true });
  assert.equal(x.controller.getSnapshot().progress?.verifying, true);
  finish(makeReleaseResult(11));
  await flushMicrotasks();
  await x.tick(12);
  assert.equal(x.controller.getSnapshot().phase, 'ready');
  assert.equal(x.controller.getSnapshot().preparedSequence, 11);
  assert.equal(x.controller.getSnapshot().lastAutoError, '');
  assert.equal(x.controller.getSnapshot().progress, null);
  x.listeners[0](message);
  assert.equal(x.controller.getSnapshot().progress, null);
  assert.deepEqual(x.applies, []);
  assert.equal(x.preparations.length, 1);

  const waiting = setupAuto();
  waiting.fixture.safe = false;
  await waiting.start();
  waiting.timers.fireIntervals();
  await flushMicrotasks();
  assert.equal(waiting.checks.length, 2);
  assert.equal(waiting.preparations.length, 1);
  assert.equal(waiting.controller.getSnapshot().autoRestart, 'waiting');
  waiting.fixture.check = makeReleaseResult(13);
  waiting.fixture.prepare = async () => makeReleaseResult(13);
  await waiting.controller.checkForUpdates();
  assert.equal(waiting.controller.getSnapshot().preparedSequence, 13);
  assert.equal(waiting.timers.timeouts.size, 1);
  waiting.fixture.check = { ...makeReleaseResult(13), available: false, release: null };
  waiting.timers.fireIntervals();
  await flushMicrotasks();
  waiting.fixture.safe = true;
  await waiting.tick(14);
  assert.equal(waiting.controller.getSnapshot().preparedSequence, null);
  assert.deepEqual(waiting.applies, []);

  const changed = setupAuto();
  changed.fixture.safe = false;
  await changed.start();
  changed.fixture.check.release!.desktop.sha256 = 'different';
  changed.fixture.prepare = async () => changed.fixture.check;
  await changed.controller.checkForUpdates();
  assert.equal(changed.preparations.length, 2);

  const late = setupAuto();
  let resolve!: (idle: boolean) => void;
  late.fixture.idle = () => new Promise(done => { resolve = done; });
  await late.start();
  late.fixture.check = { ...makeReleaseResult(12), available: false, release: null };
  await late.controller.checkForUpdates();
  resolve(true);
  await late.tick(12);
  assert.deepEqual(late.applies, []);
  assert.equal(late.controller.getSnapshot().autoRestart, null);

  for (const available of [true, false]) {
    const cached = setupAuto();
    cached.fixture.check.cached = true;
    cached.fixture.prepare = async () => ({ ...makeReleaseResult(12), reusedCache: available });
    await cached.controller.checkForUpdates();
    assert.deepEqual(cached.preparations, [{ preview: false, sequence: 12, cachedOnly: true }]);
    assert.equal(cached.controller.getSnapshot().phase, available ? 'ready' : 'idle');
    assert.equal(cached.controller.getSnapshot().prefs.autoDownload, false);
    assert.deepEqual(cached.applies, []);
  }
}

async function testRegressionFixes(): Promise<void> {
  // 1. Toggling autoDownload or autoCheck when autoInstall is off must preserve installOnExit.
  const keepExit = setupAuto();
  await keepExit.controller.checkForUpdates();
  await keepExit.controller.prepareUpdate();
  keepExit.controller.toggleInstallOnExit();
  assert.equal(keepExit.controller.getSnapshot().installOnExit, true);
  assert.equal(keepExit.controller.canApplyOnExit(), true);
  keepExit.controller.setPreference('autoDownload', true);
  assert.equal(keepExit.controller.getSnapshot().installOnExit, true);
  keepExit.controller.setPreference('autoCheck', false);
  assert.equal(keepExit.controller.getSnapshot().installOnExit, true);
  // Switching channel still clears installOnExit.
  keepExit.controller.setPreference('includePreview', false);
  assert.equal(keepExit.controller.getSnapshot().installOnExit, false);
  assert.equal(keepExit.controller.canApplyOnExit(), false);

  // 2. Dismissing a preview modal before opting into autoInstallPreview must not block it later.
  const previewOpt = setupAuto();
  previewOpt.fixture.check.channel = 'preview';
  previewOpt.fixture.prepare = async () => previewOpt.fixture.check;
  await previewOpt.start();
  assert.equal(previewOpt.controller.getSnapshot().modalOpen, true);
  previewOpt.controller.closeModal();
  previewOpt.controller.setPreference('autoInstallPreview', true);
  await flushMicrotasks();
  await previewOpt.tick(10);
  assert.deepEqual(previewOpt.applies, [true]);

  // 3. Turning autoInstall off clears stale previewNotice.
  const notice = setupAuto();
  notice.fixture.check = { ...makeReleaseResult(12), channel: 'preview' };
  notice.fixture.stable = makeReleaseResult(11);
  notice.fixture.prepare = async () => makeReleaseResult(11);
  await notice.start();
  assert.equal(notice.controller.getSnapshot().previewNotice, '0.1.12');
  notice.controller.setPreference('autoInstall', false);
  assert.equal(notice.controller.getSnapshot().previewNotice, null);

  // 4. Previous failed auto-install marker must not block manual autoDownload or cache reuse.
  const blockedStorage = new MemoryStorage();
  blockedStorage.setItem('xingshu.update.lastAutoAttempt.installed-a', '12');
  const manualReuse = setupAuto(blockedStorage);
  manualReuse.fixture.check.cached = true;
  manualReuse.fixture.prepare = async () => ({ ...makeReleaseResult(12), reusedCache: true });
  await manualReuse.controller.checkForUpdates();
  assert.equal(manualReuse.controller.getSnapshot().phase, 'ready');
  assert.equal(manualReuse.controller.getSnapshot().error, '');

  // 5. UPDATE_BUSY backoff clears stale visible error while preserving lastAutoError.
  const busyClean = setupAuto();
  busyClean.fixture.apply = async () => { throw { code: 'UPDATE_BUSY', message: 'game active' }; };
  await busyClean.start();
  await busyClean.tick(10);
  assert.equal(busyClean.controller.getSnapshot().error, '');
  assert.equal(busyClean.controller.getSnapshot().lastAutoError, 'game active');

  // 6. Failed install-on-exit clears installOnExit so the user is never trapped on close.
  const trap = setupAuto();
  await trap.controller.checkForUpdates();
  await trap.controller.prepareUpdate();
  trap.controller.toggleInstallOnExit();
  trap.fixture.apply = async () => { throw { code: 'UPDATE_BUSY', message: 'game running' }; };
  await trap.controller.applyUpdate(false, true);
  assert.equal(trap.controller.getSnapshot().installOnExit, false);
  assert.equal(trap.controller.canApplyOnExit(), false);
  assert.equal(trap.controller.getSnapshot().applyingOnExit, false);

  // 7. The automatic prompt never opens over what the user is doing; the next check asks again.
  const covered = setupAuto();
  covered.fixture.safe = false;
  const stopCovered = covered.controller.startBackgroundSync();
  await covered.tick();
  assert.equal(covered.controller.getSnapshot().result?.release?.sequence, 12);
  assert.equal(covered.controller.getSnapshot().modalOpen, false);
  covered.fixture.safe = true;
  covered.timers.fireIntervals();
  await flushMicrotasks();
  assert.equal(covered.controller.getSnapshot().modalOpen, true);
  stopCovered();
  // Unless the user has seen that release some other way in the meantime. A newer one still asks once.
  for (const how of ['bar dismissed', 'opened', 'install failed'] as const) {
    const seen = setupAuto();
    seen.fixture.safe = false;
    seen.controller.setPreference('autoDownload', true);
    const stopSeen = seen.controller.startBackgroundSync();
    await seen.tick(2);
    assert.equal(seen.controller.getSnapshot().phase, 'ready');
    assert.equal(seen.controller.getSnapshot().modalOpen, false);
    seen.fixture.safe = true;
    if (how === 'bar dismissed') seen.controller.dismissBanner();
    if (how === 'opened') {
      seen.controller.openModal();
      seen.controller.toggleInstallOnExit();
      seen.controller.toggleInstallOnExit();
    }
    if (how === 'install failed') {
      seen.fixture.apply = async () => { throw { message: 'game running' }; };
      await seen.controller.applyUpdate();
      assert.equal(seen.controller.getSnapshot().modalOpen, true);
      seen.controller.closeModal();
    }
    seen.timers.fireIntervals();
    await flushMicrotasks();
    assert.equal(seen.controller.getSnapshot().modalOpen, false, how);
    seen.fixture.check = makeReleaseResult(13);
    seen.fixture.prepare = async () => makeReleaseResult(13);
    seen.timers.fireIntervals();
    await flushMicrotasks();
    assert.equal(seen.controller.getSnapshot().modalOpen, true, how);
    stopSeen();
  }

  // 8. The reason for a failed check stays until the next check has an answer: a bar that vanishes and comes back moves the page.
  let reply: () => Promise<unknown> = () => Promise.reject(new Error('offline'));
  const bar = new AppUpdateController({
    storage: new MemoryStorage(),
    timers: new FakeTimers(),
    isDesktopRuntime: () => true,
    invoke: async <T>() => await reply() as T,
  });
  await bar.checkForUpdates();
  for (const silent of [false, true]) {
    let fail = () => {};
    reply = () => new Promise((_, reject) => { fail = () => reject(new Error('offline')); });
    const check = bar.checkForUpdates({ silent });
    assert.equal(bar.getSnapshot().phase, 'checking');
    assert.equal(bar.getSnapshot().error, 'offline');
    fail();
    await check;
    assert.equal(bar.getSnapshot().error, 'offline');
  }
  reply = async () => ({ ...makeReleaseResult(12), available: false, release: null });
  await bar.checkForUpdates();
  assert.equal(bar.getSnapshot().error, '');
}

await testPreparedUpdates();
console.log('PASS: preferences during transfer, progress, refresh while waiting, stale replies and cache-only reuse');
await runTests();
await testUpdateSafeguards();
console.log('PASS: bounded retries, release withdrawal, preview consent, sleep, active edits and install-on-exit');
await testAutomaticInstall();
console.log('PASS: opt-in, countdown, cancellation, busy tasks, isolated installation records and rollback loop prevention');
await testRegressionFixes();
console.log('PASS: regression fixes for installOnExit, preview opt-in, previewNotice, cache reuse, and close-trap prevention');
