import { useSyncExternalStore } from 'react';
import { album } from '../album.ts';

/* 有没有奖章等着演。单独放一个文件：启动栏一直都在，只为问这一句，不该把所有场景的画都载进来。 */

/** 奖章的记录存在哪里，写法见 case.ts。 */
export const KEY = 'xingshu.launcher.dockFigures.medals';

const readers = new Set<() => void>();
let any: boolean | undefined;

/** 上次留着没演的。看过小场景、却还没有奖章的记录，那是有要补发的。 */
function left(): boolean {
  try {
    const text = localStorage.getItem(KEY);
    if (text === null) return Object.keys(album()).length > 0;
    const parsed: unknown = JSON.parse(text);
    if (parsed && typeof parsed === 'object' && !Array.isArray(parsed)) {
      const untold = (parsed as { untold?: unknown }).untold;
      return Array.isArray(untold) && untold.some((item) => typeof item === 'string' && item.length > 0);
    }
    return Object.keys(album()).length > 0;
  } catch {
    return Object.keys(album()).length > 0;
  }
}

export const paradeDue = () => (any ??= left());

/** 有奖章要演了。只会从没有变成有：演出要留着，把它演完。 */
export function callParade() {
  if (paradeDue()) return;
  any = true;
  readers.forEach((tell) => tell());
}

const subscribe = (tell: () => void) => {
  readers.add(tell);
  return () => { readers.delete(tell); };
};

/** 要不要把拿到奖章的演出载进来。 */
export const useParade = () => useSyncExternalStore(subscribe, paradeDue, paradeDue);
