import { useEffect, useMemo } from 'react';
import { useCatalog } from '../mods/catalog';
import { around } from '../mods/types';
import { tellApart, toWebMod, type WebMod } from '../mods/webMod';
import { useZh } from '../shell';
import { kept } from './kept';

/**
 * 圈上的模组，照先后排好的。首页的棋盘、介绍页最上面那一行都用它，两边谁挨着谁是一样的。
 * 排好就不变：下载次数一直在涨，不能每读到一份新清单就换一次位置。
 */
export function useRing(): readonly WebMod[] {
  const zh = useZh();
  const { items } = useCatalog();
  const mods = useMemo(() => around(tellApart(items.map((item) => toWebMod(item, zh))), kept.order), [items, zh]);
  useEffect(() => {
    kept.order = mods.map((mod) => mod.id);
  }, [mods]);
  return mods;
}
