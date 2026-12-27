/** 仅比较本机 IPC 返回的小型 JSON 快照。数组顺序、嵌套字段和回执都算在内。 */
export function sameSnapshot(before: unknown, after: unknown): boolean {
  if (before === after) return true;
  if (!before || !after || typeof before !== 'object' || typeof after !== 'object') return false;
  if (Array.isArray(before)) {
    return Array.isArray(after) && before.length === after.length && before.every((v, i) => sameSnapshot(v, after[i]));
  }
  if (Array.isArray(after)) return false;
  const keys = Object.keys(before);
  return keys.length === Object.keys(after).length && keys.every((key) =>
    Object.prototype.hasOwnProperty.call(after, key) &&
    sameSnapshot((before as Record<string, unknown>)[key], (after as Record<string, unknown>)[key]));
}

/** 同一目标按「强制读取 > 普通读取 > 仅供启动」共享检查。低优先级结果不能被高优先级请求复用。 */
export function sharedCheck<T>(load: (id: string, force: boolean) => Promise<T>) {
  type Request = Promise<T | undefined>;
  type Follower = { value: Request; request: Request; release: (result?: Request) => void };
  let pending: { id: string; force: boolean; local: boolean; value: Request; follower?: Follower } | undefined;
  let latest: Request | undefined;

  // 只有启动操作要等同一目录最后一次有效检查。普通调用仍各自作废，旧 IPC 无需等它返回。
  function follow(request: Request) {
    if (pending?.value !== request) return { value: request, current: () => latest === request };
    if (!pending.follower) {
      let release!: Follower['release'];
      const value = new Promise<T | undefined>(resolve => { release = resolve; });
      pending.follower = { value, request, release };
    }
    const follower = pending.follower;
    return { value: follower.value, current: () => latest === follower.request };
  }

  function finish(request: Request) {
    if (latest !== request) return false;
    pending?.follower?.release(request);
    pending = undefined;
    return true;
  }

  function read(id: string, force = false, probe?: () => Promise<T>): Request {
    const local = force ? undefined : probe;
    if (pending?.id === id && (local || pending.force || (!force && !pending.local))) return pending.value;
    const value: Request = (local ? local() : load(id, force)).then(
      (result) => finish(value) ? result : undefined,
      (error) => {
        if (!finish(value)) return undefined;
        throw error;
      },
    );
    const follower = pending?.id === id ? pending.follower : undefined;
    if (follower) follower.request = value;
    else pending?.follower?.release();
    latest = value;
    pending = { id, force, local: Boolean(local), value, follower };
    return value;
  }

  function invalidate() {
    pending?.follower?.release();
    latest = undefined;
    pending = undefined;
  }

  const pendingFor = (id: string) => pending?.id === id ? pending.value : undefined;
  return { read, follow, invalidate, pendingFor, current: (request: Request) => latest === request };
}

/**
 * 默认页面可见时才轮询。主动操作可以在有限的回执等待期内继续读。
 * 读完再计时，主动刷新只留最后一次。
 * 发出的本机调用无法撤销，写回前用 current() 查它是否仍然有效。
 */
export function serialRefresh(
  load: (current: () => boolean) => Promise<void>,
  interval: number | (() => number),
  page: (EventTarget & { readonly hidden: boolean }) | undefined = typeof document === 'undefined' ? undefined : document,
  initialDelay = 0,
  awaitingReply?: () => boolean,
) {
  const paused = () => page?.hidden && !awaitingReply?.();
  let timer: ReturnType<typeof setTimeout> | undefined;
  let running = false;
  let queued = false;
  let stopped = false;
  let revision = 0;

  function cancel() {
    revision++;
    queued = false;
    if (timer !== undefined) clearTimeout(timer);
    timer = undefined;
  }

  async function run() {
    timer = undefined;
    if (stopped || paused()) return;
    if (running) {
      queued = true;
      return;
    }
    running = true;
    const mine = revision;
    try {
      await load(() => mine === revision && !paused());
    } finally {
      running = false;
      // 操作回执有自己的等待时间，定时轮询不能把它推迟。
      if (queued) {
        queued = false;
        void run();
      } else if (timer === undefined && !stopped && !paused()) {
        timer = setTimeout(run, typeof interval === 'number' ? interval : interval());
      }
    }
  }

  function refresh(delay = 0) {
    cancel();
    if (stopped || paused()) return;
    if (delay > 0) timer = setTimeout(run, delay);
    else void run();
  }

  const visibility = () => { if (!awaitingReply?.()) refresh(); };
  page?.addEventListener('visibilitychange', visibility);
  refresh(initialDelay);
  return {
    refresh,
    stop() {
      stopped = true;
      cancel();
      page?.removeEventListener('visibilitychange', visibility);
    },
  };
}
