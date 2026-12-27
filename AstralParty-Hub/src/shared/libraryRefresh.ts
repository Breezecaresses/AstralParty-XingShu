import type { LibrarySession } from './gameLibrary.ts';

// Submitting a sync is independent of the window. Only poll its progress
// while visible, retaining at most one wake-up if the deadline passes hidden.
export function visibleDelay(page: EventTarget & { readonly hidden: boolean }, delay: number, run: () => void) {
  const check = () => {
    if (page.hidden) {
      page.addEventListener('visibilitychange', check);
      return;
    }
    page.removeEventListener('visibilitychange', check);
    run();
  };
  const timer = setTimeout(check, delay);
  return () => {
    clearTimeout(timer);
    page.removeEventListener('visibilitychange', check);
  };
}

// A manual refresh after a passive read must reach the host once. Further
// clicks share that promise, including the time spent waiting for the host.
export function libraryRefresh(load: (force: boolean, current: () => boolean) => Promise<void>) {
  let generation = 0;
  let active: { force: boolean; done: Promise<void> } | undefined;
  let queued: { done: Promise<void>; cancel: () => void } | undefined;

  function request(force = false): Promise<void> {
    if (!active) {
      const mine = generation;
      const done = load(force, () => mine === generation).finally(() => {
        if (active?.done === done) active = undefined;
      });
      active = { force, done };
      return done;
    }
    if (!force || active.force) return active.done;
    if (queued) return queued.done;

    const before = active.done;
    let finish!: (value?: Promise<void>) => void;
    const done = new Promise<void>(resolve => { finish = resolve; });
    const cancel = () => {
      if (queued?.done !== done) return;
      clearTimeout(timer);
      queued = undefined;
      finish();
    };
    // Preserve the old maximum wait behind an unrelated, possibly stuck read.
    const timer = setTimeout(cancel, 25_000);
    queued = { done, cancel };
    const follow = () => {
      if (queued?.done !== done) return;
      clearTimeout(timer);
      queued = undefined;
      finish(request(true));
    };
    void before.then(follow, follow);
    return done;
  }

  // The host may finish a previous call, but its owner/selection is gone.
  function reset() {
    generation++;
    queued?.cancel();
    active = undefined;
  }
  return { request, reset };
}

// Library views use lastSeenAt only to break ties between connections for
// the same account. Keep every heartbeat in that case, and preserve order.
export function librarySessions(previous: LibrarySession[], next: LibrarySession[]) {
  if (previous.length !== next.length) return next;
  let heartbeat = false;
  for (let i = 0; i < next.length; i++) {
    const a = previous[i], b = next[i];
    if (a.connectionId !== b.connectionId || a.platformId !== b.platformId ||
      a.livePlayerId !== b.livePlayerId || a.connectionState !== b.connectionState ||
      a.boundRole !== b.boundRole || a.runtimeVersion !== b.runtimeVersion) return next;
    if (a.lastSeenAt !== b.lastSeenAt) heartbeat = true;
  }
  if (heartbeat && next.length > 1) {
    const seen = new Set<string>();
    for (const s of next) {
      if (s.connectionState !== 'CONNECTED') continue;
      const key = s.platformId + ':' + s.livePlayerId;
      if (seen.has(key)) return next;
      seen.add(key);
    }
  }
  return previous;
}
