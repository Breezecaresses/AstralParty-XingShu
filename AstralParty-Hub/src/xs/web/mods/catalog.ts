import { useEffect, useSyncExternalStore } from 'react';
import { current, currentItems, ensureCatalog, subscribe, type Catalog } from './catalogStore.ts';

export { catalogChanged, reloadCatalog, type Catalog } from './catalogStore.ts';

export function useCatalog(): Catalog {
  const value = useSyncExternalStore(subscribe, current, current);
  useEffect(ensureCatalog, []);
  return value;
}

/** 不显示载入状态的页面，只在内容变化时重画。 */
export function useCatalogItems(): Catalog['items'] {
  const items = useSyncExternalStore(subscribe, currentItems, currentItems);
  useEffect(ensureCatalog, []);
  return items;
}
