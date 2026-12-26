import type { WorkshopModItem } from '../../../shared/workshopClient.ts';

const text = (value: unknown) => (typeof value === 'string' ? value : '');

/**
 * 服务器给的清单先过一遍再用：没有编号或名字的丢掉，其余缺了的文字补成空的，标签只留文字。
 * 不这样做，只要一条数据缺了东西，整页都会打不开；坏数据还会存在这台设备上，重新载入也好不了。
 */
export function soundItems(items: readonly WorkshopModItem[] | null | undefined): WorkshopModItem[] {
  if (!Array.isArray(items)) return [];
  return (items as readonly WorkshopModItem[])
    .filter((item) => Boolean(text(item?.id) && text(item?.name)))
    .map((item) => ({
      ...item,
      description: text(item.description),
      author: text(item.author),
      category: text(item.category),
      tags: Array.isArray(item.tags) ? item.tags.filter((tag) => typeof tag === 'string') : [],
    }));
}
