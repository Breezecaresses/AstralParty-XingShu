import type { MouseEvent } from 'react';
import { setFlight } from '../flight';
import type { Came } from '../mod/came';
import type { WebMod } from '../mods/webMod';
import { isPlain } from '../twice';
import type { Kept } from './board/desk';

type From = NonNullable<Came['from']>;

/**
 * 离开首页时记下的样子。去看介绍再回来，外圈、选中的那一格和清单都还是刚才那样（筛选在 mods/useFilters.ts 里记）。
 * 只记在内存里，重新打开网页就从头来。
 */
interface KeptHome extends Kept {
  /** 一圈上谁挨着谁。 */
  order: readonly string[];
  /**
   * 从下面的清单里点开了哪一个。key 是那时在浏览器历史里的哪一条，回到同一条才停在这一行上；
   * 从介绍页点“首页”退回来时不知道是哪一条，写空的，就是接下来打开的那个首页。
   */
  row: { key: string; id: string };
}

export const kept: KeptHome = { o: null, id: '', paused: null, entered: false, focus: false, order: [], row: { key: '', id: '' } };

/** 要从首页去看这个模组了。 */
export function leaveFor(mod: WebMod, from: From) {
  setFlight(mod.to, from);
  kept.id = mod.id;
  if (from === 'list') kept.row = { key: (window.history.state as { key?: string } | null)?.key ?? 'default', id: mod.id };
}

/** 首页上去看一个模组的链接，都带这几样。从哪儿点的跟着地址走：介绍页的“首页”靠它退回原处。 */
export const lookAt = (mod: WebMod, from: From) => ({
  to: mod.to,
  state: { from } satisfies Came,
  viewTransition: true,
  onClick: (event: MouseEvent) => {
    if (isPlain(event)) leaveFor(mod, from);
  },
});
