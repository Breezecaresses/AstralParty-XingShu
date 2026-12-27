import {
  readWorkshopSnapshot, requestWorkshopMods, writeCachedWorkshopMods, type WorkshopModItem,
} from '../../../shared/workshopClient.ts';
import { soundItems } from './soundItems.ts';

/** 同一份公开清单供路由和所有已挂载页面使用。 */
export interface Catalog {
  status: 'loading' | 'ready' | 'stale' | 'failed';
  items: readonly WorkshopModItem[];
  busy: boolean;
}

const FRESH_MS = 60_000;
const RETRY_MS = 1500;
const listeners = new Set<() => void>();
let onlineCycle = 0;
let catalog: Catalog | null = null;
let readAt = 0;
let savedAt = 0;
let retryAt = 0;
let retryTimer: ReturnType<typeof setTimeout> | undefined;
let reading: Promise<void> | null = null;

export function current(): Catalog {
  if (!catalog) {
    const snapshot = readWorkshopSnapshot();
    const items = soundItems(snapshot?.data.items);
    savedAt = snapshot?.savedAt ?? 0;
    catalog = { status: items.length ? 'ready' : 'loading', items, busy: false };
  }
  return catalog;
}

function cancelRetry() {
  if (retryTimer === undefined) return;
  clearTimeout(retryTimer);
  retryTimer = undefined;
}

function retryIfNeeded() {
  if (listeners.size && !reading && current().status !== 'ready' && navigator.onLine !== false) void reloadCatalog();
}

// 路由预读失败后，online 可能早于页面挂载。多处订阅共用一次到期补读，失败不循环。
function scheduleRetry(now: number) {
  if (!listeners.size || retryTimer !== undefined) return;
  retryTimer = setTimeout(() => {
    retryTimer = undefined;
    retryIfNeeded();
  }, Math.min(retryAt - now, RETRY_MS));
}

// 一个页面可能同时显示详情、相邻模组和相关推荐。恢复网络只需重试一次。
function backOnline() {
  // 有时 online 比先前的网络错误更早送达，等那次请求结算后再决定。
  if (reading) void reading.then(retryIfNeeded);
  else retryIfNeeded();
}

export function subscribe(listener: () => void) {
  if (!listeners.size) {
    onlineCycle++;
    window.addEventListener('online', backOnline);
  }
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
    if (!listeners.size) {
      window.removeEventListener('online', backOnline);
      cancelRetry();
    }
  };
}

export const currentItems = () => current().items;

function set(next: Partial<Catalog>) {
  catalog = { ...current(), ...next };
  listeners.forEach((listener) => listener());
}

// 来自 JSON 的公开数据。只比较实际内容，不因服务端调换字段顺序就重建整圈。
// 遇到异常深的记录直接用新值，不能让一个超深字段阻塞整份清单。
function sameValue(a: unknown, b: unknown, depth = 0): boolean {
  if (Object.is(a, b)) return true;
  if (!a || !b || typeof a !== 'object' || typeof b !== 'object' || depth >= 32) return false;
  if (Array.isArray(a)) {
    if (!Array.isArray(b) || a.length !== b.length) return false;
    for (let i = 0; i < a.length; i++) if (!sameValue(a[i], b[i], depth + 1)) return false;
    return true;
  }
  if (Array.isArray(b)) return false;
  const keys = Object.keys(a);
  if (keys.length !== Object.keys(b).length) return false;
  const left = a as Record<string, unknown>, right = b as Record<string, unknown>;
  for (const key of keys) {
    if (!Object.prototype.hasOwnProperty.call(b, key) || !sameValue(left[key], right[key], depth + 1)) return false;
  }
  return true;
}

/** next 是本次整理得到的新数组。只改某一个下载次数时，其余条目仍可复用。 */
function reuseRows(before: Catalog['items'], next: WorkshopModItem[]): Catalog['items'] {
  if (!before.length) return next;
  let ordered = before.length === next.length;
  let byId: Map<string, WorkshopModItem> | undefined;
  for (let i = 0; i < next.length; i++) {
    let old: WorkshopModItem | undefined = before[i];
    if (old?.id !== next[i].id) {
      ordered = false;
      byId ??= new Map(before.map((item) => [item.id, item]));
      old = byId.get(next[i].id);
    }
    if (old && sameValue(old, next[i])) next[i] = old;
    else ordered = false;
  }
  return ordered ? before : next;
}

/** 后台重读相同清单时沿用整列引用，棋盘不重新排版，预取定时器也不用重启。 */
async function refresh() {
  set({ busy: true, ...(current().items.length ? {} : { status: 'loading' }) });
  try {
    const result = await requestWorkshopMods('all', '');
    const before = current().items;
    const items = soundItems(result.items);
    const shared = reuseRows(before, items);
    readAt = Date.now();
    retryAt = 0;
    // 同一分钟内的手动复查不反复写同一份清单。正常到期复查仍续存本地的 24 小时缓存。
    if (!items.length || shared !== before || !savedAt || readAt < savedAt || readAt - savedAt >= FRESH_MS) {
      savedAt = writeCachedWorkshopMods({ ...result, items }) ? readAt : 0;
    }
    set({ status: 'ready', items: shared, busy: false });
  } catch {
    // 路由先读，很快失败时，组件接着挂载不用马上重发。用户重试和恢复联网不受限制。
    retryAt = Date.now() + RETRY_MS;
    set({ status: current().items.length ? 'stale' : 'failed', busy: false });
  }
}

/** 开始通知之前先登记这次读取，同时挂载的组件只发一份请求。 */
export function reloadCatalog(): Promise<void> {
  if (reading) return reading;
  cancelRetry();
  retryAt = 0;
  const started = onlineCycle;
  reading = Promise.resolve().then(refresh).finally(() => {
    reading = null;
    // 路由预读或换页期间曾无人监听，恢复联网后才收到旧网络错误。只为接手的页面补读一次。
    if (started !== onlineCycle && retryAt) scheduleRetry(Date.now());
  });
  return reading;
}

export function ensureCatalog(): void {
  const now = Date.now();
  if (retryAt > now) scheduleRetry(now);
  else if (retryAt || !readAt || now < readAt || now - readAt > FRESH_MS) void reloadCatalog();
}

/** 工坊里刚变了一件。正在读的那一次可能是变之前发出去的，等它读完再读一次。 */
export const catalogChanged = (): Promise<void> => (reading ? reading.then(reloadCatalog) : reloadCatalog());
