import { useSyncExternalStore } from 'react';
import type { DeskStore, DeskView } from './desk';

/** 只跟着其中一项重画。骰子的点数一秒要变十几次，别的地方不用跟着画。 */
export function useDesk<K extends keyof DeskView>(store: DeskStore, key: K): DeskView[K] {
  return useSyncExternalStore(store.subscribe, () => store.get()[key]);
}
