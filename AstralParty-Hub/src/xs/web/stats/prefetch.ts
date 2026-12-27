import { readStats, statsQuery } from '../../../pages/workshop-atelier/statsRequests.ts';
import { webApiBaseUrl } from '../../../shared/runtime.ts';
import { readView, wireOf, type Wire } from './address.ts';
import { troubleOf, type Trouble } from './trouble.ts';
import type { Stats } from './types.ts';

/** 数字和筛选条件总是一起记。 */
export interface Read {
  wire: Wire;
  stats: Stats;
  at: number;
}

// 保留原页面的八份展示缓存。底层请求缓存仍由 readStats 按服务器 TTL 管理。
const FRESH = 120_000;
const MOST = 8;
const kept = new Map<string, Read>();
export const statsKey = (wire: Wire) => `${webApiBaseUrl()}/api/stats/matches?${statsQuery(wire)}`;
export const keptStats = (key: string) => kept.get(key);
export const isFresh = (read: Read | undefined) => read !== undefined && Date.now() - read.at < FRESH;

function keep(key: string, read: Read) {
  kept.delete(key);
  kept.set(key, read);
  for (const old of kept.keys()) {
    if (kept.size <= MOST) break;
    kept.delete(old);
  }
}

// 页面还在下载时请求就可能结束。收到回复时就记下时间，包括限流的截止时间。
function load(key: string, signal: AbortSignal, refresh = false) {
  return readStats<Stats>(key, signal, refresh).then(
    (stats) => ({ stats, at: Date.now(), trouble: null }),
    (error: unknown) => ({ stats: null, at: Date.now(), trouble: troubleOf(error) }),
  );
}

interface Arrival {
  key: string;
  task: ReturnType<typeof load>;
  stop: AbortController;
  detach: () => void;
}

let arrival: Arrival | undefined;
let watching = 0;

function takeArrival() {
  const pending = arrival;
  arrival = undefined;
  pending?.detach();
  return pending;
}

function cancelArrival() {
  takeArrival()?.stop.abort();
}

/** 只由进入全服统计的路由调用。最多留一个等着页面接手的请求，不提前更新画面缓存。 */
export function preloadStats(params: URLSearchParams, signal: AbortSignal): void {
  if (signal.aborted || watching) return;
  const key = statsKey(wireOf(readView(params)));
  if (arrival?.key !== key) cancelArrival();
  if (isFresh(kept.get(key))) return;

  const previous = takeArrival();
  const stop = previous?.stop ?? new AbortController();
  arrival = {
    key, stop, task: previous?.task ?? load(key, stop.signal),
    detach: () => signal.removeEventListener('abort', cancelArrival),
  };
  signal.addEventListener('abort', cancelArrival, { once: true });
}

interface StatsRequest {
  key: string;
  wire: Wire;
  refresh: boolean;
  delay: number;
}

/** 仍在原来的定时器里读。路由和页面同一份条件时，连已经返回的错误也一起接过来。 */
export function watchStats({ key, wire, refresh, delay }: StatsRequest, update: (busy: boolean, trouble: Trouble | null) => void) {
  watching++;
  if (refresh || arrival?.key !== key) cancelArrival();
  if (!refresh && isFresh(kept.get(key))) {
    update(false, null);
    return () => { watching--; };
  }

  update(true, null);
  let stop: AbortController | undefined;
  const timer = setTimeout(async () => {
    const take = takeArrival();
    stop = take?.stop ?? new AbortController();
    const { signal } = stop;
    let result = await (take?.task ?? load(key, signal, refresh));
    // 页面可能一直挂在后台。过期限流不再显示，仍在限流时也不能按普通缓存时长重试。
    const expires = result.trouble?.kind === 'limit' ? result.trouble.until : result.at + FRESH;
    if (take && !signal.aborted && Date.now() >= expires) {
      result = await load(key, signal);
    }
    if (signal.aborted) return;
    if (result.stats) keep(key, { wire, stats: result.stats, at: result.at });
    update(false, result.trouble);
  }, delay);

  return () => {
    watching--;
    clearTimeout(timer);
    stop?.abort();
    // 定时器还没启动就离开了。留到本轮末尾，立即重新挂载的页面仍能接手。
    const left = arrival;
    if (left) queueMicrotask(() => {
      if (!watching && arrival === left) cancelArrival();
    });
  };
}
