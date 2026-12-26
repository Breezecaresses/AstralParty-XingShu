/**
 * 介绍页最上面那一行格子：首页那一圈拉直了，正在看的是第 0 格，在正中间；往右是 1、2、3，往左是 -1、-2、-3。
 * 这里只算哪一格放哪个，画和动都在 Strip.tsx。由 web_mod_page.test.ts 看住。
 */

/** 每一边至少画这么多格：窗口再宽也不会露出空的一段。 */
const LEAST = 38;
/** 掷到最远的那一格时，它外面还看得见的格子。 */
const BEYOND = 12;

const wrap = (k: number, n: number) => ((k % n) + n) % n;

export interface Line<T> {
  /** 第 k 格放哪个。没有可放的是空格子：正在看的还没有读到，或者圈上还没有模组。 */
  on: (k: number) => T | undefined;
  /** 第 -left 格到第 right 格正好一圈，各不相同；再往外就是重复的了。 */
  left: number;
  right: number;
  /** 每一边画多少格。 */
  side: number;
  /** 掷骰子到了第几格。chance 是 0 到 1 之间的随机数。没有别的可去时是 0。 */
  roll: (chance: number) => number;
}

export function lineOf<T extends { id: string }>(ring: readonly T[], here: T | null): Line<T> {
  const found = here ? ring.findIndex((one) => one.id === here.id) : -1;
  // 没有上架的、还没有读到的，不在圈上：当作圈的末尾多出来一格，别的先后都不变。
  const all: ReadonlyArray<T | undefined> = found < 0 ? [...ring, here ?? undefined] : ring;
  const at = found < 0 ? ring.length : found;
  const n = all.length;
  const right = Math.floor(n / 2);
  return {
    on: (k) => {
      if (!k) return here ?? undefined;
      return ring.length ? all[wrap(at + k, n)] : undefined;
    },
    left: Math.floor((n - 1) / 2),
    right,
    side: Math.max(LEAST, right + BEYOND),
    roll: (chance) => {
      const k = n > 1 ? 1 + Math.floor(chance * (n - 1)) : 0;
      return k > right ? k - n : k;
    },
  };
}

/** 从一个换到另一个，近的那一边要走几格，往右是正的。有一个不在圈上时是 0。 */
export function hop(ring: ReadonlyArray<{ id: string }>, from: string, to: string): number {
  const [a, b] = [from, to].map((id) => ring.findIndex((one) => one.id === id));
  if (a < 0 || b < 0) return 0;
  const k = wrap(b - a, ring.length);
  return k > ring.length / 2 ? k - ring.length : k;
}
