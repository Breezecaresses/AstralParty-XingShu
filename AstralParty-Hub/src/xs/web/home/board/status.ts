import type { Catalog } from '../../mods/catalogStore.ts';

export type Status = 'ready' | 'loading' | 'empty' | 'failed';

/** 只有完整清单明确为空，才显示空棋盘。搜索无匹配和保留旧表仍走正常交互。 */
export function boardStatus({ items, status }: Catalog): Status {
  if (items.length) return 'ready';
  if (status === 'ready') return 'empty';
  return status === 'loading' ? 'loading' : 'failed';
}

export const emptyTitle = (zh: boolean) => zh ? '暂时没有模组。' : 'no mods yet.';
