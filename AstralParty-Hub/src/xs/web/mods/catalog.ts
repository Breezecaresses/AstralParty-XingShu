import { useEffect, useSyncExternalStore } from 'react';
import { fetchWorkshopMods, readCachedWorkshopMods, type WorkshopModItem } from '../../../shared/workshopClient.ts';
import { soundItems } from './soundItems.ts';

/**
 * 工坊清单。整个网页共用一份：先拿出上次存在这台设备上的，同时去读新的；换页回来不用重新等。
 *
 * - loading：还没有任何清单可以看。
 * - ready：看到的就是最新的（或者正在后台核对）。
 * - stale：没读到新的，看到的是上次的。
 * - failed：没读到，也没有上次的。
 */
export interface Catalog {
  status: 'loading' | 'ready' | 'stale' | 'failed';
  items: readonly WorkshopModItem[];
  /** 正在读。 */
  busy: boolean;
}

const FRESH_MS = 60_000;
const listeners = new Set<() => void>();
let catalog: Catalog | null = null;
let readAt = 0;
let reading: Promise<void> | null = null;

function set(next: Partial<Catalog>) {
  catalog = { ...current(), ...next };
  listeners.forEach((listener) => listener());
}

function current(): Catalog {
  if (!catalog) {
    const items = soundItems(readCachedWorkshopMods()?.items);
    catalog = { status: items.length ? 'ready' : 'loading', items, busy: false };
  }
  return catalog;
}

/** 重新读一次。正在读时再点，等的是同一次。 */
export function reloadCatalog(): Promise<void> {
  reading ??= (async () => {
    set({ busy: true, ...(current().items.length ? {} : { status: 'loading' }) });
    try {
      const items = soundItems((await fetchWorkshopMods('all', '')).items);
      readAt = Date.now();
      set({ status: 'ready', items, busy: false });
    } catch {
      set({ status: current().items.length ? 'stale' : 'failed', busy: false });
    } finally {
      reading = null;
    }
  })();
  return reading;
}

/** 工坊里刚变了一件。正在读的那一次可能是变之前发出去的，等它读完再读一次。 */
export const catalogChanged = (): Promise<void> => (reading ? reading.then(reloadCatalog) : reloadCatalog());

const subscribe = (listener: () => void) => {
  listeners.add(listener);
  return () => listeners.delete(listener);
};

export function useCatalog(): Catalog {
  const value = useSyncExternalStore(subscribe, current, current);
  useEffect(() => {
    if (Date.now() - readAt > FRESH_MS) void reloadCatalog();
    // 断网时打开的，网络恢复后自己再读一次。
    const back = () => {
      if (current().status !== 'ready') void reloadCatalog();
    };
    window.addEventListener('online', back);
    return () => window.removeEventListener('online', back);
  }, []);
  return value;
}
