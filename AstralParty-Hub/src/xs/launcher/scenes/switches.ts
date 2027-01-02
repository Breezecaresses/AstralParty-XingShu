import { useSyncExternalStore } from 'react';

/* 设置里的小开关，只记在这台电脑上。 */

export const read = (key: string) => {
  try {
    return localStorage.getItem(key);
  } catch {
    return null;
  }
};
export const write = (key: string, value: string) => {
  try {
    localStorage.setItem(key, value);
  } catch {
    // 存不了，这次打开期间也算数。
  }
};

/** 一个开关，没动过就是开着。key 是它存在哪里。 */
export function keptSwitch(key: string) {
  const readers = new Set<() => void>();
  let on = read(key) !== 'off';
  return {
    now: () => on,
    turn: (next: boolean) => {
      on = next;
      write(key, on ? 'on' : 'off');
      readers.forEach((tell) => tell());
    },
    subscribe: (tell: () => void) => {
      readers.add(tell);
      return () => { readers.delete(tell); };
    },
  };
}

/** 开关现在开没开着，变了会重画。 */
export const useSwitch = ({ subscribe, now }: ReturnType<typeof keptSwitch>) => useSyncExternalStore(subscribe, now, now);
