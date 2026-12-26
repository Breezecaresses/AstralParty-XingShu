// In-memory only. Route changes must not restart identical requests or reset
// the server's backoff. Private keys include the session and verified binding.
export const REFRESH_DELAY = 15_000;
const MINUTE = 60_000;
const MAX_RETRY_DELAY_MS = 5 * MINUTE;
export const PROFILE_CACHE_MS = 5 * MINUTE;

// Return a replacement only for a partially usable list. A completely bad
// response must not be cached as a legitimate empty history.
export function checkMatchList<T extends { time: number; heroId: number; mapId: number; rank: number;
  replayId?: string; version?: string }>(matches: T[] | null | undefined, now = Date.now()): T[] | undefined {
  if (matches == null) return;
  if (!Array.isArray(matches)) throw new Error('PROFILE_INVALID_MATCHES');
  const valid = matches.filter(row => row && Number.isSafeInteger(row.time) && row.time > 0
    && (row.time < 1e12 ? row.time * 1000 : row.time) <= now
    && Number.isSafeInteger(row.heroId) && row.heroId > 0 && row.heroId <= 1_000_000 && Number.isSafeInteger(row.mapId)
    && Number.isSafeInteger(row.rank) && row.rank >= 0 && row.rank <= 64
    && (row.replayId == null || typeof row.replayId === 'string') && (row.version == null || typeof row.version === 'string'));
  if (valid.length === matches.length) return;
  if (!valid.length) throw new Error('PROFILE_INVALID_MATCHES');
  return valid;
}

export class ProfileRateLimit extends Error {
  readonly until: number;
  constructor(until: number) {
    super('查询过于频繁（HTTP 429），请稍后再试');
    this.until = until;
  }
}

export function retryAt(header: string | null, now = Date.now()) {
  const ms = header && /^\d+$/.test(header) ? Number(header) * 1000 : Date.parse(header ?? '') - now;
  const clamped = Number.isFinite(ms) && ms > 0
    ? Math.min(Math.max(ms, REFRESH_DELAY), MAX_RETRY_DELAY_MS)
    : MINUTE;
  return now + clamped;
}

type Change = 'session' | 'sync' | 'local-sync' | 'qq';
type Lane = 'public' | 'cloud' | 'device' | 'qq';
interface RequestEntry {
  lane: Lane;
  controller: AbortController;
  promise: Promise<unknown>;
  completedAt: number;
  expires: number;
  canAbort: () => boolean;
  subscribers: number;
  done: boolean;
}

const cancelled = () => new DOMException('Request cancelled', 'AbortError');

// Each caller has its own cancellation signal. Only the last subscriber can
// abort shared work. A bounded queue also covers quick switches between UIDs.
export class ProfileRequests {
  private entries = new Map<string, RequestEntry>();
  private running = 0;
  private queue: Array<() => void> = [];
  private blockedUntil = 0;
  private starts: number[] = [];
  private now: () => number;
  private session = 0;
  private listeners = new Set<(change: Change) => void>();
  private owner: string | null = null;
  private ownerListeners = new Set<() => void>();

  private readonly maxEntries: number;

  constructor(now = () => Date.now(), maxEntries = 64) {
    this.now = now;
    this.maxEntries = Math.max(1, maxEntries);
  }

  retryTime(lane: Lane) { return lane === 'device' ? 0 : this.blockedUntil; }

  // Count wire requests, including both halves of a web cloud read. Desktop
  // requests are counted by the Rust transport, including after a route change.
  reserveHttp() {
    const now = this.now();
    this.starts = this.starts.filter(t => t > now - MINUTE && t <= now);
    this.blockedUntil = Math.min(this.blockedUntil, now + MAX_RETRY_DELAY_MS);
    if (this.starts.length >= 20) this.blockedUntil = Math.max(this.blockedUntil, this.starts[0] + MINUTE);
    if (this.blockedUntil > now) throw new ProfileRateLimit(this.blockedUntil);
    this.starts.push(now);
  }

  throttle(until: number) {
    const now = this.now();
    const bounded = Number.isFinite(until) ? Math.min(until, now + MAX_RETRY_DELAY_MS) : now + MINUTE;
    this.blockedUntil = Math.max(Math.min(this.blockedUntil, now + MAX_RETRY_DELAY_MS), bounded);
    return new ProfileRateLimit(this.blockedUntil);
  }

  // Tauri serializes HubError, so it cannot pass an Error prototype through IPC.
  requestError(error: unknown) {
    if (error instanceof ProfileRateLimit) return this.throttle(error.until);
    const detail = error as { code?: string; message?: string; context?: { status?: number; retryAt?: number } } | null;
    if (detail?.code !== 'PROFILE_RATE_LIMIT' && detail?.context?.status !== 429) {
      if (!(error instanceof Error) && typeof detail?.message === 'string') {
        return Object.assign(new Error(detail.message), { code: detail.code });
      }
      return error;
    }
    const until = detail?.context?.retryAt;
    return this.throttle(typeof until === 'number' && Number.isFinite(until) && until > this.now()
      ? until : this.now() + MINUTE);
  }

  deadline(lane: Lane, identity: string) {
    return this.entries.get(lane + ':' + identity)?.expires ?? this.now();
  }

  // A completed sync can contain the same authenticated payload as a normal
  // read. Publish that snapshot without scheduling another HTTP request.
  primeCloud(identity: string, value: unknown) {
    const key = 'cloud:' + identity;
    this.entries.get(key)?.controller.abort();
    const completedAt = this.now();
    this.entries.set(key, {
      lane: 'cloud', controller: new AbortController(), promise: Promise.resolve(value),
      completedAt, expires: completedAt + PROFILE_CACHE_MS, done: true, subscribers: 0, canAbort: () => false,
    });
  }

  get privateSession() { return this.session; }

  get cloudOwner() { return this.owner; }

  subscribeOwner(listener: () => void) {
    this.ownerListeners.add(listener);
    return () => { this.ownerListeners.delete(listener); };
  }

  // A different binding is not a different login. Only the authenticated
  // service response (or an explicit session change) can change this UID.
  observeOwner(uid: string | null) {
    if (uid === this.owner) return;
    this.owner = uid;
    for (const [key, entry] of this.entries) {
      if (entry.lane === 'cloud' && entry.done) this.entries.delete(key);
    }
    this.ownerListeners.forEach(listener => listener());
  }

  subscribePrivate(listener: (change: Change) => void) {
    this.listeners.add(listener);
    return () => { this.listeners.delete(listener); };
  }

  clearPrivate(change: Change = 'session', keepCloud?: string) {
    this.session++;
    if (change === 'session') this.observeOwner(null);
    for (const [key, entry] of this.entries) {
      if (entry.lane === 'public') continue;
      if (change === 'sync' && keepCloud && key === 'cloud:' + keepCloud && entry.done) continue;
      this.entries.delete(key);
      entry.controller.abort();
    }
    this.listeners.forEach(listener => listener(change));
  }

  private schedule<T>(lane: Lane, signal: AbortSignal, work: () => Promise<T>): Promise<T> {
    return new Promise<T>((resolve, reject) => {
      const start = () => {
        signal.removeEventListener('abort', remove);
        if (signal.aborted) { reject(cancelled()); return; }
        this.running++;
        void (async () => {
          try {
            if (this.retryTime(lane) > this.now()) throw new ProfileRateLimit(this.blockedUntil);
            resolve(await work());
          } catch (e) {
            reject(this.requestError(e));
          } finally {
            this.running--;
            this.queue.shift()?.();
          }
        })();
      };
      const remove = () => {
        this.queue = this.queue.filter(item => item !== start);
        reject(cancelled());
      };
      if (this.running < 2) start();
      else if (this.queue.length >= 12) reject(new Error('PROFILE_BUSY'));
      else {
        this.queue.push(start);
        signal.addEventListener('abort', remove, { once: true });
      }
    });
  }

  async read<T>(lane: Lane, identity: string, work: (signal: AbortSignal, capExpiry: (until: number) => void) => Promise<T>,
                signal?: AbortSignal, refresh = false, options: { maxAge?: number; native?: boolean } = {}): Promise<T> {
    const { maxAge = PROFILE_CACHE_MS, native = false } = options;
    if (signal?.aborted) throw cancelled();
    const now = this.now();
    const key = lane + ':' + identity;
    for (const [k, item] of this.entries) {
      if (item.done && (item.expires <= now || (item.lane === 'device' && item.completedAt + REFRESH_DELAY <= now))) {
        this.entries.delete(k);
      }
    }
    let entry = this.entries.get(key);
    if (!entry || entry.controller.signal.aborted || (entry.done && (refresh || entry.completedAt + maxAge <= now))) {
      if (this.retryTime(lane) > now) throw new ProfileRateLimit(this.blockedUntil);
      let started = false, expires = Infinity;
      const capExpiry = (until: number) => { expires = Math.min(expires, until); };
      const controller = new AbortController();
      const request = this.schedule(lane, controller.signal, async () => {
        started = true;
        const timeout = setTimeout(() => controller.abort(), native ? 22_000 : lane === 'public' ? 12_000 : 15_000);
        try {
          // readProfilePages handles abort itself so it can return partial data.
          if (lane === 'device') return await work(controller.signal, capExpiry);
          const timedOut = new Promise<never>((_, reject) => {
            controller.signal.addEventListener('abort', () => reject(cancelled()), { once: true });
          });
          return await Promise.race([work(controller.signal, capExpiry), timedOut]);
        } finally {
          clearTimeout(timeout);
        }
      });
      const created: RequestEntry = {
        controller, lane, promise: request, completedAt: 0, expires: 0, subscribers: 0, done: false,
        // A running Tauri invoke cannot be aborted from JavaScript. Keep the
        // job available for a remount instead of starting another invocation.
        canAbort: () => !native || !started,
      };
      this.entries.set(key, created);
      request.then(() => {
        created.done = true;
        created.completedAt = this.now();
        created.expires = Math.min(expires, created.completedAt + PROFILE_CACHE_MS);
        if (this.entries.size > this.maxEntries) {
          for (const [k, item] of this.entries) {
            if (item.done) this.entries.delete(k);
            if (this.entries.size <= this.maxEntries) break;
          }
        }
      }, () => {
        if (this.entries.get(key) === created) this.entries.delete(key);
      });
      entry = created;
    }
    const shared = entry;
    shared.subscribers++;
    let stop!: () => void;
    const aborted = new Promise<never>((_, reject) => { stop = () => reject(cancelled()); });
    signal?.addEventListener('abort', stop, { once: true });
    try {
      return await Promise.race([shared.promise as Promise<T>, aborted]);
    } finally {
      signal?.removeEventListener('abort', stop);
      shared.subscribers--;
      if (!shared.done && !shared.subscribers && shared.canAbort()) shared.controller.abort();
    }
  }
}

export const profileRequests = new ProfileRequests();
