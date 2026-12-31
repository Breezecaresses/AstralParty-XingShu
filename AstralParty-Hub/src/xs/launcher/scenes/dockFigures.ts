import { useSyncExternalStore } from 'react';

/* 底栏上的小人露不露面、上次是哪一个，只记在这台电脑上。 */

const SHOWN = 'xingshu.launcher.dockFigures';
const LAST = 'xingshu.launcher.dockFigures.last';

const read = (key: string) => {
  try {
    return localStorage.getItem(key);
  } catch {
    return null;
  }
};
const write = (key: string, value: string) => {
  try {
    localStorage.setItem(key, value);
  } catch {
    // 存不了，这次打开期间也算数。
  }
};

const readers = new Set<() => void>();
let shown = read(SHOWN) !== 'off';

const subscribe = (tell: () => void) => {
  readers.add(tell);
  return () => { readers.delete(tell); };
};
const show = (on: boolean) => {
  shown = on;
  write(SHOWN, on ? 'on' : 'off');
  readers.forEach((tell) => tell());
};

export const useDockFigures = () => [useSyncExternalStore(subscribe, () => shown, () => shown), show] as const;

interface Choices<T> {
  only?: T;
  often: readonly T[];
  others: readonly T[];
}

/** 有要多放的（春节的那些）时，十次里有七次从它们当中挑。 */
const OFTEN = 0.7;

/** 随机挑一个，不和上次打开时的一样。有只属于今天的，先放它；上次刚放过，这次就放别的。 */
export function draw<T extends { id: string }>({ only, often, others }: Choices<T>, last: string | null, random = Math.random): T | undefined {
  if (only && only.id !== last) return only;
  const fresh = (from: readonly T[]) => from.filter((one) => one.id !== last);
  const [first, second] = random() < OFTEN ? [often, others] : [others, often];
  // 能放的都刚放过，就还放它。
  const from = [fresh(first), fresh(second), [...often, ...others]].find((list) => list.length) ?? [];
  return from[Math.min(from.length - 1, Math.floor(random() * from.length))];
}

let picked: { id: string } | undefined;

/** 这次打开启动器放哪一个。换到别的页面再回来还是它。 */
export function sceneNow<T extends { id: string }>(choices: Choices<T>): T | undefined {
  const all = [...(choices.only ? [choices.only] : []), ...choices.often, ...choices.others];
  const kept = all.find((one) => one.id === picked?.id);
  if (kept) return kept;
  const next = draw(choices, read(LAST));
  if (next) {
    picked = next;
    write(LAST, next.id);
  }
  return next;
}
