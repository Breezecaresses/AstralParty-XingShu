import type { WorkshopModItem } from '../../../shared/workshopClient.ts';

const text = (value: unknown) => (typeof value === 'string' ? value : '');
const strings = (value: unknown): string[] =>
  Array.isArray(value) ? value.filter((s): s is string => typeof s === 'string') : [];

// 首屏会读封面、交叉分类和平台筛选。旧缓存里这些字段也可能不符合新格式。
function clean(item: WorkshopModItem): WorkshopModItem {
  const row = {
    ...item,
    description: text(item.description),
    author: text(item.author),
    category: text(item.category),
    categoryLabel: text(item.categoryLabel),
    tags: strings(item.tags),
    platforms: strings(item.platforms),
  };
  if (item.slug != null) row.slug = text(item.slug);
  if (item.previewUrl != null) row.previewUrl = text(item.previewUrl);
  if (item.secondaryCategories != null) row.secondaryCategories = strings(item.secondaryCategories);
  if (item.platformLabels != null) row.platformLabels = strings(item.platformLabels);
  if (item.versions != null) {
    row.versions = Array.isArray(item.versions) ? item.versions
      .filter((version) => version && typeof version === 'object' && !Array.isArray(version))
      .map((version) => ({ ...version, platforms: strings(version.platforms) })) : [];
  }
  return row;
}

/**
 * 服务器给的清单先过一遍再用：没有编号或名字的丢掉，其余缺了的文字补成空的，标签只留文字。
 * 不这样做，只要一条数据缺了东西，整页都会打不开；坏数据还会存在这台设备上，重新载入也好不了。
 */
export function soundItems(items: readonly WorkshopModItem[] | null | undefined): WorkshopModItem[] {
  if (!Array.isArray(items)) return [];
  return (items as readonly WorkshopModItem[])
    .filter((item) => Boolean(text(item?.id).trim() && text(item?.name).trim()))
    .map(clean);
}
