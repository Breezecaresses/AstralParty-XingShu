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

interface Drawn {
  id: string;
  from?: string;
}

interface Choices<T> {
  only?: T;
  often: readonly T[];
  others: readonly T[];
  rare?: readonly T[];
}

/** 有要多放的（春节的那些）时，十次里有七次从它们当中挑。 */
const OFTEN = 0.7;
/** 五十次里有一次藏着隐藏款。 */
const RARE = 0.02;

/** 随机挑一个，不和上次打开时的一样。有只属于今天的，先放它；上次刚放过，这次就放别的。隐藏款抽中了比什么都先放。 */
export function draw<T extends Drawn>({ only, often, others, rare = [] }: Choices<T>, last: string | null, random = Math.random): T | undefined {
  const fresh = (from: readonly T[]) => from.filter((one) => (one.from ?? one.id) !== last);
  const one = (from: readonly T[]) => from[Math.min(from.length - 1, Math.floor(random() * from.length))];
  if (rare.length && random() < RARE) return one(fresh(rare).length ? fresh(rare) : rare);
  if (only && only.id !== last) return only;
  const [first, second] = random() < OFTEN ? [often, others] : [others, often];
  // 能放的都刚放过，就还放它。
  const from = [fresh(first), fresh(second), [...often, ...others]].find((list) => list.length) ?? [];
  return one(from);
}

let picked: { scene: string; rare?: string } | undefined;

/** 这次打开启动器放哪一个，换到别的页面再回来还是它。抽中隐藏款时，平时放的是它变之前的样子。 */
export function sceneNow<T extends Drawn>(choices: Choices<T>): { scene: T; rare?: T } | undefined {
  const usual = [...(choices.only ? [choices.only] : []), ...choices.often, ...choices.others];
  const kept = () => usual.find((one) => one.id === picked?.scene);
  if (!kept()) {
    const next = draw(choices, read(LAST));
    if (!next) return undefined;
    picked = next.from ? { scene: next.from, rare: next.id } : { scene: next.id };
    write(LAST, picked.scene);
  }
  const scene = kept();
  return scene && { scene, rare: choices.rare?.find((one) => one.id === picked?.rare) };
}

/** 隐藏款已经看到了，这次打开期间不再放。 */
export const rareSeen = () => {
  if (picked) picked = { scene: picked.scene };
};
