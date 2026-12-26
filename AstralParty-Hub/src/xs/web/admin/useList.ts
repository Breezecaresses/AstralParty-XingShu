import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { mainSpot, useHandOver } from '../focus';
import { useZh } from '../shell';
import { useDesk } from './desk';
import { swapped } from './rules';
import type { Reading } from './useRead';
import type { Settled } from './useWork';

/**
 * 一件一件处理的清单共用的规矩：
 * - 换上新读到的清单以后，紧接着的一下点击不算。
 * - 服务器说某一件变了，重新读；读完那一件已经不在清单里的，原因写到右下角，焦点交给清单。
 */
export function useList<T extends { id: string }, D extends { items: T[] } = { items: T[] }>(read: Reading<D & { items: T[] }>, nameOf: (item: T) => string) {
  const zh = useZh();
  const { notify } = useDesk();
  const hand = useHandOver();
  const top = useRef<HTMLUListElement>(null);
  const [settledAt] = useState<Settled>(() => ({ current: -Infinity }));
  const lost = useRef<{ item: T; why: string } | null>(null);
  const items = read.data?.items ?? [];

  useLayoutEffect(() => {
    settledAt.current = performance.now();
  }, [read.at, settledAt]);

  useEffect(() => {
    if (!lost.current || read.busy) return;
    const { item, why } = lost.current;
    lost.current = null;
    if (read.trouble || items.some(({ id }) => id === item.id)) return;
    notify(false, zh ? `${nameOf(item)}：${why}` : `${nameOf(item)}: ${why}`);
    hand(() => top.current ?? mainSpot());
  });

  return {
    items,
    top,
    settledAt,
    /** 处理完一件，换成新的样子。这时已经换了筛选、这一份里没有它的，重新读：它可能刚好该在这里。 */
    settle: (next: T, others: (item: T) => T = (item) => item) => {
      let here = false;
      read.change((data) => {
        here = data.items.some(({ id }) => id === next.id);
        // 答复里带着的个数是处理之前的，不再用它。
        return { ...data, items: swapped(data.items, next).map(others), stats: undefined };
      });
      if (!here) read.again();
    },
    onLost: (item: T, why: string) => {
      lost.current = { item, why };
      read.again();
    },
  };
}
