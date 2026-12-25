export type AppUpdateRelease = {
  version: string;
  sequence: number;
  notes: string;
  desktop: { size: number; sha256?: string };
  android: { versionCode: number };
};

export type AppUpdateCheckResult = {
  available: boolean;
  channel?: 'stable' | 'preview' | 'unknown';
  legacyStartup?: boolean;
  cached?: boolean;
  reusedCache?: boolean;
  installationId?: string | null;
  currentVersion: string;
  canApply: boolean;
  release: AppUpdateRelease | null;
  releaseUrl: string;
  downloadSource?: string;
  checkWarning?: string;
  message: string;
};

export type AppUpdatePreferences = {
  autoCheck: boolean;
  includePreview: boolean;
  autoDownload: boolean;
  autoInstall: boolean;
  autoInstallPreview: boolean;
};

export type AppUpdatePhase = 'idle' | 'checking' | 'downloading' | 'ready' | 'applying';

export type UpdateProgress = {
  downloaded: number;
  total: number;
  bytesPerSecond: number;
  verifying: boolean;
};

export type AppUpdateState = {
  progress: UpdateProgress | null;
  isDesktopRuntime: boolean;
  buildVersion: string | null;
  buildLoadFailed: boolean;
  prefs: AppUpdatePreferences;
  phase: AppUpdatePhase;
  result: AppUpdateCheckResult | null;
  previewNotice: string | null;
  preparedSequence: number | null;
  installOnExit: boolean;
  applyingOnExit: boolean;
  autoRestart: 'waiting' | number | null;
  lastCheckedAt: number | null;
  lastCheckOrigin: 'auto' | 'manual' | null;
  lastAutoError: string;
  error: string;
  bannerDismissedSequence: number | null;
  modalOpen: boolean;
  autoPromptedSequence: number | null;
};

export interface UpdateStorageLike {
  getItem(key: string): string | null;
  setItem(key: string, value: string): void;
}

export interface UpdateTimerApi {
  setTimeout(fn: () => void, ms: number): unknown;
  clearTimeout(id: unknown): void;
  setInterval(fn: () => void, ms: number): unknown;
  clearInterval(id: unknown): void;
}

export type UpdateInvokeFn = <T = unknown>(command: string, args?: Record<string, unknown>) => Promise<T>;

/** What is about to happen: the countdown restarts XingShu, the prompt opens by itself, or the update installs on the way out. */
export type UpdateMoment = 'restart' | 'prompt' | 'exit';

export type AppUpdateControllerDeps = {
  invoke: UpdateInvokeFn;
  isDesktopRuntime: () => boolean;
  storage?: UpdateStorageLike | null;
  timers?: UpdateTimerApi;
  now?: () => number;
  canInterrupt?: (moment: UpdateMoment) => boolean;
  progressChannel?: (receive: (data: UpdateProgress) => void) => unknown;
  startupDelayMs?: number;
  intervalMs?: number;
};

export const UPDATE_PREF_KEYS = {
  autoCheck: 'xingshu.update.autoCheck',
  includePreview: 'xingshu.update.includePreview',
  autoDownload: 'xingshu.update.autoDownload',
  autoInstall: 'xingshu.update.autoInstall',
  autoInstallPreview: 'xingshu.update.autoInstallPreview',
} as const;

export const RESTART_SECONDS = 10;
function attemptKey(result: AppUpdateCheckResult | null): string | null {
  const id = result?.installationId;
  return id ? `xingshu.update.lastAutoAttempt.${id}` : null;
}
export const DEFAULT_STARTUP_DELAY_MS = 1100;
export const DEFAULT_CHECK_INTERVAL_MS = 30 * 60 * 1000;

function readBoolPref(storage: UpdateStorageLike | null | undefined, key: string, fallback: boolean): boolean {
  if (!storage) return fallback;
  try {
    const raw = storage.getItem(key);
    if (raw === 'true' || raw === '1') return true;
    if (raw === 'false' || raw === '0') return false;
  } catch {
    // Ignore storage read errors in restricted WebViews.
  }
  return fallback;
}

function writeBoolPref(storage: UpdateStorageLike | null | undefined, key: string, value: boolean): void {
  if (!storage) return;
  try {
    storage.setItem(key, value ? 'true' : 'false');
  } catch {
    // Ignore storage write errors in restricted WebViews.
  }
}

export function extractErrorMessage(err: unknown): string {
  if (err instanceof Error) return err.message;
  if (typeof err === 'object' && err !== null && 'message' in err) {
    return String((err as { message?: unknown }).message);
  }
  return String(err);
}

export function loadUpdatePreferences(storage?: UpdateStorageLike | null): AppUpdatePreferences {
  const autoCheck = readBoolPref(storage, UPDATE_PREF_KEYS.autoCheck, true);
  const autoDownload = readBoolPref(storage, UPDATE_PREF_KEYS.autoDownload, false);
  const includePreview = readBoolPref(storage, UPDATE_PREF_KEYS.includePreview, true);
  const autoInstall = autoCheck && autoDownload && readBoolPref(storage, UPDATE_PREF_KEYS.autoInstall, false);
  return {
    autoCheck,
    includePreview,
    autoDownload,
    autoInstall,
    autoInstallPreview: autoInstall && includePreview && readBoolPref(storage, UPDATE_PREF_KEYS.autoInstallPreview, false),
  };
}

export function allowsAutoInstall(prefs: AppUpdatePreferences, result: AppUpdateCheckResult): boolean {
  return prefs.autoInstall && (result.channel === 'stable'
    || (result.channel === 'preview' && prefs.includePreview && prefs.autoInstallPreview));
}

function canAutoPrepare(
  prefs: AppUpdatePreferences,
  result: AppUpdateCheckResult | null,
  preparedSequence: number | null,
): result is AppUpdateCheckResult & { release: AppUpdateRelease } {
  return Boolean(
    prefs.autoCheck && prefs.autoDownload
    && result?.available
    && result.release
    && result.canApply
    && (!prefs.autoInstall || allowsAutoInstall(prefs, result))
    && !result.checkWarning
    && preparedSequence !== result.release.sequence,
  );
}

export class AppUpdateController {
  private readonly invoke: UpdateInvokeFn;
  private readonly progressChannel: AppUpdateControllerDeps['progressChannel'];
  private downloadGeneration = 0;
  private readonly detectDesktop: () => boolean;
  private readonly storage: UpdateStorageLike | null;
  private readonly timers: UpdateTimerApi;
  private retryCount = 0;
  private retrySequence: number | null = null;
  private readonly canInterrupt: (moment: UpdateMoment) => boolean;
  private readonly now: () => number;
  private readonly startupDelayMs: number;
  private readonly intervalMs: number;

  private state: AppUpdateState;
  private readonly listeners = new Set<() => void>();
  private inFlight: Promise<void> | null = null;
  private buildLoaded = false;
  private schedulerRefCount = 0;
  private startupTimer: unknown = null;
  private periodicTimer: unknown = null;
  private restartTimer: unknown = null;
  private restartGeneration = 0;
  private deferredSequence: number | null = null;

  constructor(deps: AppUpdateControllerDeps) {
    this.invoke = deps.invoke;
    this.progressChannel = deps.progressChannel;
    this.detectDesktop = deps.isDesktopRuntime;
    this.storage = deps.storage ?? null;
    this.timers = deps.timers ?? {
      setTimeout: (fn, ms) => globalThis.setTimeout(fn, ms),
      clearTimeout: (id) => globalThis.clearTimeout(id as ReturnType<typeof setTimeout>),
      setInterval: (fn, ms) => globalThis.setInterval(fn, ms),
      clearInterval: (id) => globalThis.clearInterval(id as ReturnType<typeof setInterval>),
    };
    this.canInterrupt = deps.canInterrupt ?? (() => true);
    this.now = deps.now ?? (() => Date.now());
    this.startupDelayMs = deps.startupDelayMs ?? DEFAULT_STARTUP_DELAY_MS;
    this.intervalMs = deps.intervalMs ?? DEFAULT_CHECK_INTERVAL_MS;
    this.state = {
      progress: null,
      isDesktopRuntime: this.detectDesktop(),
      buildVersion: null,
      buildLoadFailed: false,
      prefs: loadUpdatePreferences(this.storage),
      phase: 'idle',
      installOnExit: false,
      applyingOnExit: false,
      autoRestart: null,
      result: null,
      previewNotice: null,
      preparedSequence: null,
      lastCheckedAt: null,
      lastCheckOrigin: null,
      lastAutoError: '',
      error: '',
      bannerDismissedSequence: null,
      modalOpen: false,
      autoPromptedSequence: null,
    };
  }

  getSnapshot = (): AppUpdateState => this.state;

  subscribe = (listener: () => void): (() => void) => {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  };

  private setState(patch: Partial<AppUpdateState>): void {
    this.state = { ...this.state, ...patch };
    for (const listener of this.listeners) {
      listener();
    }
  }

  async ensureBuildLoaded(): Promise<void> {
    const desktop = this.detectDesktop();
    if (desktop !== this.state.isDesktopRuntime) {
      this.setState({ isDesktopRuntime: desktop });
    }
    if (!desktop || this.buildLoaded) return;
    this.buildLoaded = true;
    try {
      const build = await this.invoke<{ version?: string }>('get_app_build');
      if (build && typeof build.version === 'string' && build.version.trim()) {
        this.setState({ buildVersion: build.version, buildLoadFailed: false });
      } else {
        this.setState({ buildLoadFailed: true });
      }
    } catch {
      this.setState({ buildLoadFailed: true });
    }
  }

  startBackgroundSync(): () => void {
    this.schedulerRefCount++;
    if (this.schedulerRefCount === 1) {
      void this.ensureBuildLoaded();
      this.rescheduleTimers(true);
      this.scheduleRestart();
    }
    return () => {
      this.schedulerRefCount = Math.max(0, this.schedulerRefCount - 1);
      if (this.schedulerRefCount === 0) {
        this.clearTimers();
        this.clearRestart();
      }
    };
  }

  private clearTimers(): void {
    if (this.startupTimer !== null) {
      this.timers.clearTimeout(this.startupTimer);
      this.startupTimer = null;
    }
    if (this.periodicTimer !== null) {
      this.timers.clearInterval(this.periodicTimer);
      this.periodicTimer = null;
    }
  }

  private rescheduleTimers(scheduleStartup: boolean): void {
    this.clearTimers();
    if (!this.state.prefs.autoCheck || !this.detectDesktop() || this.schedulerRefCount <= 0) {
      return;
    }
    if (scheduleStartup) {
      this.startupTimer = this.timers.setTimeout(() => {
        this.startupTimer = null;
        if (this.state.prefs.autoCheck) {
          void this.checkForUpdates({ silent: true });
        }
      }, this.startupDelayMs);
    }
    if (this.intervalMs > 0) {
      this.periodicTimer = this.timers.setInterval(() => {
        if (this.state.prefs.autoCheck) {
          void this.checkForUpdates({ silent: true });
        }
      }, this.intervalMs);
    }
  }

  private clearRestart(): void {
    this.restartGeneration++;
    if (this.restartTimer !== null) this.timers.clearTimeout(this.restartTimer);
    this.restartTimer = null;
    if (this.state.autoRestart !== null) this.setState({ autoRestart: null });
  }

  private deferRestart(): void {
    if (this.state.installOnExit) this.setState({ installOnExit: false });
    this.deferredSequence = this.state.result?.release?.sequence ?? null;
    this.clearRestart();
  }

  private canRestart(sequence: number): boolean {
    const { phase, prefs, result, preparedSequence } = this.state;
    return this.schedulerRefCount > 0 && this.detectDesktop()
      && prefs.autoCheck && prefs.autoDownload && prefs.autoInstall
      && phase === 'ready' && preparedSequence === sequence
      && sequence !== this.deferredSequence && result?.available === true
      && result.canApply && !result.checkWarning && result.release?.sequence === sequence
      && allowsAutoInstall(prefs, result);
  }

  private blockedAttempt(sequence: number, result = this.state.result): boolean {
    const key = attemptKey(result);
    try {
      return !key || !this.storage || this.storage.getItem(key) === String(sequence);
    } catch {
      return true;
    }
  }

  private scheduleRestart(): void {
    const sequence = this.state.preparedSequence;
    if (sequence === null || !this.canRestart(sequence) || this.state.autoRestart !== null
        || this.blockedAttempt(sequence) || this.state.installOnExit) return;
    if (this.retrySequence !== sequence) {
      this.retrySequence = sequence;
      this.retryCount = 0;
    }
    const generation = ++this.restartGeneration;
    this.setState({ autoRestart: 'waiting', bannerDismissedSequence: null });
    void this.checkIdle(sequence, generation, false);
  }

  private async checkIdle(sequence: number, generation: number, finalCheck: boolean): Promise<void> {
    const current = () => generation === this.restartGeneration && this.canRestart(sequence);
    if (!current()) return;
    try {
      const waitForIdle = () => {
        this.setState({
          autoRestart: 'waiting',
          modalOpen: typeof this.state.autoRestart === 'number' ? false : this.state.modalOpen,
        });
        this.restartTimer = this.timers.setTimeout(() => void this.checkIdle(sequence, generation, false), 30000);
      };
      const started = this.now();
      const idle = this.canInterrupt('restart') && await this.invoke<boolean>('app_update_idle');
      if (!current()) return;
      const elapsed = this.now() - started;
      if (idle !== true || !this.canInterrupt('restart') || (finalCheck && (elapsed < 0 || elapsed > 2500))) {
        waitForIdle();
        return;
      }
      if (finalCheck) {
        await this.applyUpdate(true);
        return;
      }

      // Use successive ticks so a suspended WebView still gives the user time to cancel.
      let lastTick = this.now();
      const tick = (seconds: number) => {
        if (!current()) return;
        const elapsed = this.now() - lastTick;
        lastTick = this.now();
        if (elapsed < 0 || elapsed > 2500 || !this.canInterrupt('restart')) {
          waitForIdle();
          return;
        }
        if (seconds === 0) {
          void this.checkIdle(sequence, generation, true);
          return;
        }
        this.setState({ autoRestart: seconds, modalOpen: true });
        this.restartTimer = this.timers.setTimeout(() => tick(seconds - 1), 1000);
      };
      tick(RESTART_SECONDS);
    } catch (error) {
      if (!current()) return;
      this.deferRestart();
      this.setState({ error: extractErrorMessage(error), modalOpen: true });
    }
  }

  setPreference<K extends keyof AppUpdatePreferences>(key: K, value: AppUpdatePreferences[K]): void {
    if (this.state.prefs[key] === value || this.state.phase === 'applying') return;
    if (key === 'autoInstall' && value && !this.state.prefs.autoCheck) return;
    if (key === 'autoInstallPreview' && value && (!this.state.prefs.autoInstall || !this.state.prefs.includePreview)) return;
    const nextPrefs: AppUpdatePreferences = { ...this.state.prefs, [key]: value };
    if (key === 'autoInstall' && value) {
      nextPrefs.autoDownload = true;
      this.deferredSequence = null;
      writeBoolPref(this.storage, UPDATE_PREF_KEYS.autoDownload, true);
    }
    if (key === 'autoInstallPreview' && value) {
      this.deferredSequence = null;
    }
    if (!nextPrefs.autoCheck || !nextPrefs.autoDownload) {
      nextPrefs.autoInstall = false;
      writeBoolPref(this.storage, UPDATE_PREF_KEYS.autoInstall, false);
    }
    if (!nextPrefs.autoInstall || !nextPrefs.includePreview) {
      nextPrefs.autoInstallPreview = false;
      writeBoolPref(this.storage, UPDATE_PREF_KEYS.autoInstallPreview, false);
    }
    if (!nextPrefs.autoInstall || key === 'includePreview' || key === 'autoInstallPreview') {
      this.clearRestart();
    }
    writeBoolPref(this.storage, UPDATE_PREF_KEYS[key], value);

    // Turning off installation is not a request to discard a valid download.
    const switchChannel = (key === 'autoInstallPreview' || (key === 'autoInstall' && value && this.state.phase !== 'downloading'))
      && (this.state.previewNotice || (this.state.result?.channel === 'preview' && !nextPrefs.autoInstallPreview));
    if (key === 'includePreview' || switchChannel) {
      const resetPhase = this.state.phase === 'ready' ? 'idle' : this.state.phase;
      this.setState({
        prefs: nextPrefs,
        phase: resetPhase,
        result: null,
        previewNotice: null,
        preparedSequence: null,
        installOnExit: false,
        error: '',
        lastAutoError: '',
      });
      if (nextPrefs.autoCheck && this.detectDesktop()) {
        void this.checkForUpdates({ silent: true });
      }
      return;
    }

    if (key === 'autoCheck') {
      this.setState({
        prefs: nextPrefs,
        previewNotice: nextPrefs.autoInstall ? this.state.previewNotice : null,
        lastAutoError: '',
      });
      this.rescheduleTimers(false);
      if (value && this.detectDesktop()) {
        void this.checkForUpdates({ silent: true });
      }
      return;
    }

    this.setState({
      prefs: nextPrefs,
      previewNotice: nextPrefs.autoInstall ? this.state.previewNotice : null,
    });
    if (value && this.detectDesktop() && canAutoPrepare(nextPrefs, this.state.result, this.state.preparedSequence)
        && (!nextPrefs.autoInstall || !this.blockedAttempt(this.state.result.release.sequence))) {
      void this.prepareUpdate({ silent: true });
    } else if (key === 'autoInstall' || key === 'autoInstallPreview') {
      this.scheduleRestart();
    }
  }

  /** A release the user has opened, closed or waved away counts as prompted: it never opens by itself again. */
  private seenSequence(): number | null {
    return this.state.result?.release?.sequence ?? this.state.autoPromptedSequence;
  }

  openModal = (): void => {
    this.setState({ modalOpen: true, autoPromptedSequence: this.seenSequence() });
  };

  private shouldDeferOnDismiss(): boolean {
    if (this.state.installOnExit) return false;
    if (this.state.autoRestart !== null) return true;
    return Boolean(this.state.result && allowsAutoInstall(this.state.prefs, this.state.result));
  }

  closeModal = (): void => {
    if (this.state.phase === 'applying') return;
    if (this.shouldDeferOnDismiss()) this.deferRestart();
    this.setState({ modalOpen: false, autoPromptedSequence: this.seenSequence() });
  };

  dismissError = (): void => {
    this.setState({ error: '' });
  };

  dismissBanner = (): void => {
    if (this.state.phase === 'applying') return;
    if (this.shouldDeferOnDismiss()) this.deferRestart();
    const seq = this.state.result?.release?.sequence ?? this.state.bannerDismissedSequence;
    this.setState({ bannerDismissedSequence: seq, autoPromptedSequence: this.seenSequence() });
  };

  async checkForUpdates(options?: { silent?: boolean }): Promise<void> {
    const silent = options?.silent ?? false;
    if (this.state.phase === 'applying' || typeof this.state.autoRestart === 'number' || this.state.installOnExit) return;
    if (this.inFlight) {
      return silent ? undefined : this.inFlight;
    }
    if (!this.detectDesktop()) {
      if (!silent) {
        this.setState({ error: '当前处于浏览器网页预览模式，检查并安装 Hub 更新请在桌面端应用中使用。' });
      }
      return;
    }

    // Invalidate outstanding idle replies before looking for a newer signed release.
    // A visible countdown or an explicit install-on-exit remains uninterrupted.
    const wasWaiting = this.state.autoRestart === 'waiting';
    if (wasWaiting) this.clearRestart();
    const previewSnapshot = this.state.prefs.includePreview;
    const run = (async () => {
      // What went wrong last time stays until this check has an answer: a bar that goes away and comes back moves the page under the mouse.
      this.setState({ phase: 'checking' });
      try {
        let next = await this.invoke<AppUpdateCheckResult>('check_app_update', { preview: previewSnapshot });
        let previewNotice: string | null = null;
        const { autoInstall, autoInstallPreview } = this.state.prefs;
        // A combined feed returns only its newest release. A newer preview must
        // not hide a stable release, or become the download target without consent.
        if (previewSnapshot && autoInstall && !autoInstallPreview
            && next.available && next.release && next.channel !== 'stable') {
          const combined = next;
          try {
            const stable = await this.invoke<AppUpdateCheckResult>('check_app_update', { preview: false });
            if (stable.available && stable.channel === 'stable' && stable.release && !stable.checkWarning) {
              previewNotice = combined.channel === 'preview' ? combined.release!.version : null;
              next = stable;
            } else if (stable.checkWarning) {
              next = { ...combined, checkWarning: stable.checkWarning };
            }
          } catch (error) {
            next = { ...combined, checkWarning: extractErrorMessage(error) };
          }
        }
        if (this.state.prefs.includePreview !== previewSnapshot) {
          this.setState({ phase: 'idle' });
          return;
        }
        const releaseSeq = next.available && next.release ? next.release.sequence : null;
        const alreadyPrepared = releaseSeq !== null && this.state.preparedSequence === releaseSeq
          && this.state.result?.release?.desktop.sha256 === next.release?.desktop.sha256
          && this.state.result?.channel === next.channel
          && this.state.result?.installationId === next.installationId;
        if (alreadyPrepared) next = {
          ...next, legacyStartup: this.state.result?.legacyStartup, reusedCache: this.state.result?.reusedCache,
        };
        const blocked = this.state.prefs.autoInstall && releaseSeq !== null && next.canApply && this.blockedAttempt(releaseSeq, next);
        const shouldAutoOpenModal = Boolean(
          silent
          && !(allowsAutoInstall(this.state.prefs, next) && !blocked && next.canApply && !next.checkWarning)
          && next.available
          && next.release
          && this.state.autoPromptedSequence !== next.release.sequence
          // Never cover what the user is in the middle of. The bar already tells them; the next check asks again.
          && this.canInterrupt('prompt'),
        );
        this.setState({
          phase: alreadyPrepared ? 'ready' : 'idle',
          result: next,
          previewNotice,
          installOnExit: alreadyPrepared && this.state.installOnExit,
          preparedSequence: alreadyPrepared ? this.state.preparedSequence : null,
          lastCheckedAt: this.now(),
          lastCheckOrigin: silent ? 'auto' : 'manual',
          lastAutoError: '',
          error: blocked && this.state.prefs.autoInstall ? '此版本未确认启动成功或无法保存更新记录，已暂停自动安装。可手动重试。' : '',
          autoPromptedSequence: shouldAutoOpenModal && next.release
            ? next.release.sequence
            : this.state.autoPromptedSequence,
          modalOpen: shouldAutoOpenModal ? true : this.state.modalOpen,
        });

        if (!blocked && canAutoPrepare(this.state.prefs, next, this.state.preparedSequence)) {
          await this.prepareInternal(next.release.sequence, previewSnapshot, { silent });
        } else if (!blocked && !alreadyPrepared && next.cached && next.available && next.release
            && next.canApply && !next.checkWarning) {
          // A manual-download user may reuse a complete ZIP, never start a fresh transfer.
          await this.prepareInternal(next.release.sequence, previewSnapshot, { silent, cachedOnly: true });
        } else if (alreadyPrepared) {
          this.scheduleRestart();
        }
      } catch (err) {
        const msg = extractErrorMessage(err);
        if (silent) {
          this.setState({
            phase: this.state.preparedSequence !== null ? 'ready' : 'idle',
            lastCheckOrigin: 'auto',
            lastAutoError: msg,
          });
        } else {
          this.setState({
            phase: this.state.preparedSequence !== null ? 'ready' : 'idle',
            lastCheckOrigin: 'manual',
            error: msg,
          });
        }
        if (wasWaiting) this.scheduleRestart();
      } finally {
        this.inFlight = null;
      }
    })();

    this.inFlight = run;
    return run;
  }

  private async prepareInternal(
    sequence: number,
    preview: boolean,
    options?: { silent?: boolean; cachedOnly?: boolean },
  ): Promise<void> {
    const silent = options?.silent ?? false;
    const generation = ++this.downloadGeneration;
    this.setState({
      phase: 'downloading', progress: null,
      error: silent ? this.state.error : '',
    });
    try {
      const selectedChannel = this.state.result?.channel;
      const progress = this.progressChannel?.(data => {
        if (generation !== this.downloadGeneration || this.state.phase !== 'downloading') return;
        if (!Number.isSafeInteger(data.total) || data.total <= 0 || !Number.isSafeInteger(data.downloaded)
            || data.downloaded < 0 || data.downloaded > data.total
            || !Number.isFinite(data.bytesPerSecond) || data.bytesPerSecond < 0) return;
        this.setState({ progress: data });
      });
      const next = await this.invoke<AppUpdateCheckResult>('prepare_app_update', {
        ...(progress ? { progress } : {}),
        ...(options?.cachedOnly ? { cachedOnly: true } : {}),
        preview: preview && selectedChannel !== 'stable',
        sequence,
      });
      if (this.state.prefs.includePreview !== preview) {
        this.setState({ phase: 'idle', preparedSequence: null });
        return;
      }
      if (options?.cachedOnly && !next.reusedCache) {
        this.setState({ phase: 'idle', preparedSequence: null });
        return;
      }
      if (!next.available || !next.canApply || next.checkWarning || next.release?.sequence !== sequence || next.channel !== selectedChannel
          || next.release.desktop.sha256 !== this.state.result?.release?.desktop.sha256
          || next.installationId !== this.state.result?.installationId) {
        throw new Error(next.checkWarning || '更新包状态已变化，请重新检查。');
      }
      this.setState({
        phase: 'ready',
        result: next,
        preparedSequence: sequence,
        error: '',
        lastAutoError: '',
      });
      this.scheduleRestart();
    } catch (err) {
      const msg = extractErrorMessage(err);
      this.setState({
        phase: 'idle',
        preparedSequence: null,
        ...(silent ? { lastAutoError: msg } : { error: msg }),
      });
    } finally {
      if (this.state.progress) this.setState({ progress: null });
    }
  }

  async prepareUpdate(options?: { silent?: boolean }): Promise<void> {
    const silent = options?.silent ?? false;
    if (this.inFlight) return silent ? undefined : this.inFlight;
    const sequence = this.state.result?.release?.sequence;
    if (sequence === undefined || this.state.phase !== 'idle' || !this.state.result?.available
        || !this.state.result.canApply || this.state.result.checkWarning) return;
    if (!this.detectDesktop()) {
      if (!silent) {
        this.setState({ error: '当前处于浏览器网页预览模式，下载与安装更新请在桌面端应用中使用。' });
      }
      return;
    }

    const previewSnapshot = this.state.prefs.includePreview;
    const run = this.prepareInternal(sequence, previewSnapshot, { silent }).finally(() => {
      this.inFlight = null;
    });
    this.inFlight = run;
    return run;
  }

  canApplyOnExit = (): boolean => {
    const { result, phase, preparedSequence, installOnExit } = this.state;
    return Boolean(
      this.detectDesktop()
      && !this.inFlight
      && installOnExit
      && phase === 'ready'
      && preparedSequence !== null
      && result?.available
      && result.canApply
      && !result.checkWarning
      && !result.legacyStartup
      && result.release?.sequence === preparedSequence,
    );
  };

  toggleInstallOnExit = (): void => {
    const { phase, preparedSequence, result } = this.state;
    if (phase !== 'ready' || preparedSequence === null || !result?.canApply
        || result.checkWarning || result.legacyStartup) return;
    const enabled = !this.state.installOnExit;
    this.deferRestart();
    this.setState({ installOnExit: enabled, modalOpen: false, bannerDismissedSequence: null });
  };

  async applyUpdate(automatic = false, onExit = false): Promise<void> {
    if (this.inFlight) return this.inFlight;
    if (!this.detectDesktop()) {
      this.setState({ installOnExit: false, error: '当前处于浏览器网页预览模式，重启更新请在桌面端应用中使用。' });
      return;
    }

    const { result, phase, preparedSequence } = this.state;
    if (phase !== 'ready' || preparedSequence === null || !result?.available || !result.canApply
        || result.checkWarning || result.release?.sequence !== preparedSequence) {
      if (onExit && this.state.installOnExit) this.setState({ installOnExit: false });
      return;
    }
    if (automatic && !this.canRestart(preparedSequence)) return;
    if (onExit && (!this.state.installOnExit || result.legacyStartup)) {
      if (this.state.installOnExit) this.setState({ installOnExit: false });
      return;
    }
    if ((automatic || onExit) && !this.canInterrupt(onExit ? 'exit' : 'restart')) {
      this.deferRestart();
      this.setState({ error: '请先保存修改并完成当前操作，再安装更新。', modalOpen: true });
      return;
    }
    this.deferRestart();
    const run = (async () => {
      this.setState({ phase: 'applying', applyingOnExit: onExit, modalOpen: true, error: '' });
      const key = attemptKey(result);
      let previousAttempt: string | null = null;
      try {
        // Persist before handoff. A rejected IPC means the running Hub never handed off.
        try {
          if (key && this.storage) {
            previousAttempt = this.storage.getItem(key);
            this.storage.setItem(key, String(preparedSequence));
          } else if (automatic) {
            throw new Error('无法识别安装目录。');
          }
        } catch {
          if (automatic) throw new Error('无法保存更新记录，已暂停自动安装。');
        }
        await this.invoke('apply_app_update', {
          automatic, onExit, allowPreview: this.state.prefs.autoInstallPreview,
        });
      } catch (err) {
        try {
          if (key && this.storage?.getItem(key) === String(preparedSequence)) {
            this.storage.setItem(key, previousAttempt ?? '');
          }
        } catch { /* Leave manual installation available. */ }
        const code = (err as { code?: string } | null)?.code;
        const stale = code === 'UPDATE_STALE';
        const retry = automatic && code === 'UPDATE_BUSY' && this.retryCount < 2 && this.schedulerRefCount > 0;
        const msg = extractErrorMessage(err);
        this.setState({
          phase: stale ? 'idle' : 'ready',
          applyingOnExit: false,
          installOnExit: false,
          preparedSequence: stale ? null : preparedSequence,
          result: stale ? null : result,
          error: retry ? '' : msg,
          ...(retry ? { lastAutoError: msg } : {}),
          modalOpen: !stale && !retry,
          bannerDismissedSequence: null,
        });
        if (retry) {
          this.deferredSequence = null;
          const generation = ++this.restartGeneration;
          this.setState({ autoRestart: 'waiting' });
          this.restartTimer = this.timers.setTimeout(
            () => void this.checkIdle(preparedSequence, generation, false), 60000 * ++this.retryCount,
          );
        }
      } finally {
        this.inFlight = null;
      }
    })();

    this.inFlight = run;
    return run;
  }
}
