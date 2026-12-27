import { useDeferredValue, useMemo, useRef, useState } from 'react';
import { reloadCatalog, useCatalog } from '../mods/catalog';
import { countTypes, isNarrowed, ofType, passes } from '../mods/filters';
import { findAll } from '../mods/search';
import { useFilters } from '../mods/useFilters';
import { Page } from '../Page';
import { Board } from './board/Board';
import type { Asked } from './board/Stage';
import { boardStatus } from './board/status';
import { kept } from './kept';
import { ModList } from './ModList';
import { useRing } from './useRing';

const reload = () => void reloadCatalog();

/** 这个网页是从外面打开的，还没有来过首页。来过的、刷新的不算：滚动的位置要回到原处，清单得一开始就在。 */
const isFresh = () => kept.o === null && (performance.getEntriesByType('navigation')[0] as PerformanceNavigationTiming | undefined)?.type === 'navigate';

/**
 * 首页，也是模组页：上面一圈棋盘，每格一个模组；下面是完整的清单。
 * 搜索和筛选只有一份，两边一起变。
 */
export function HomePage() {
  const catalog = useCatalog();
  const mods = useRing();
  const [filters, change] = useFilters();
  const input = useRef<HTMLInputElement>(null);
  const status = boardStatus(catalog);

  // 多个命中按相关度排列，仍要找到棋盘上的原位。倒序登记，重复引用也取第一次出现的位置。
  const positions = useMemo(() => {
    const index = new Map<(typeof mods)[number], number>();
    for (let i = mods.length - 1; i >= 0; i--) index.set(mods[i], i);
    return index;
  }, [mods]);

  const asked = useMemo<Asked>(() => {
    const { q, category, tag, channel, format } = filters;
    const narrowed = isNarrowed(filters);
    // 类别放在最后筛：清单上每个类别按钮写的个数，点下去就是看到的个数。
    const some = tag || channel || format
      ? mods.filter((mod) => passes(mod.item, { category: '', tag, channel, format }))
      : mods;
    const matched = q ? findAll(some, q).map(({ item }) => item) : some;
    const shown = category ? ofType(matched, category) : matched;
    const counts = countTypes(some);
    return {
      filters,
      change,
      hits: mods.length && (q || narrowed) ? shown.map((mod) => positions.get(mod) ?? -1) : null,
      counts,
      found: q ? countTypes(matched) : counts,
      wider: q && narrowed && !shown.length ? (some.length === mods.length ? matched.length : findAll(mods, q).length) : 0,
    };
  }, [change, filters, mods, positions]);

  // 刚打开时先摆棋盘，紧接着再摆下面的清单：两样一起摆，手机上会卡住一两秒。
  // 换页回来、刷新时两样一起摆出来，滚动的位置才回得去。
  const [fresh] = useState(isFresh);
  const listed = useDeferredValue(status === 'ready', fresh ? false : undefined);

  return (
    <Page>
      <Board mods={mods} status={status} reload={reload} asked={asked} input={input} />
      {status === 'ready' && listed
        ? <ModList mods={mods} asked={asked} stale={catalog.status === 'stale'} busy={catalog.busy} reload={reload} />
        : (status === 'loading' || status === 'ready') && <div className="xsl-soon" />}
    </Page>
  );
}
