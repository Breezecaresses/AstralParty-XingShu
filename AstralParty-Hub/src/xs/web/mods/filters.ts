import { compareModsByHeat, modSupportsChannelFilter, type WorkshopModItem } from '../../../shared/workshopClient.ts';
import { TYPES, type TypeId } from './types.ts';

/**
 * 筛选都写在地址里，可以收藏、可以分享，刷新和返回都还在。首页和作者的主页都这样。
 * 名字沿用旧网页的：q、category、tag、channel、sort。旧的 format 也认，只是界面上不再有它的入口。
 */
export interface ModFilters {
  q: string;
  category: string;
  tag: string;
  channel: string;
  sort: ModSort;
  format: string;
}

export type ModSort = 'kind' | 'updated' | 'downloads' | 'heat' | 'created' | 'size';

const CATEGORIES = ['optimization', 'skin', 'card', 'voice_vfx'];
const CHANNELS = ['PC', 'STEAM_CN', 'TAPTAP', 'BILIBILI', 'WEGAME', 'ANDROID_CN'];
const FORMATS = ['xspkg', 'native_config', 'bundle_mod', 'external_archive'];
const PC = ['STEAM_CN', 'TAPTAP', 'BILIBILI', 'WEGAME'];

/** 文件格式写给人看的名字。只有从旧链接进来才看得到。 */
export function formatName(format: string, zh: boolean): string {
  if (format === 'xspkg') return zh ? '.xspkg 扩展包' : '.xspkg package';
  if (format === 'native_config') return zh ? '独立模组' : 'Standalone';
  if (format === 'bundle_mod') return zh ? '资源替换' : 'Bundle mod';
  if (format === 'external_archive') return zh ? '外部整包' : 'External archive';
  return format;
}

const known = (list: readonly string[], value: string | null) => (value && list.includes(value) ? value : '');

export function readFilters(params: URLSearchParams): ModFilters {
  const sort = params.get('sort');
  return {
    q: (params.get('q') ?? '').trim(),
    category: known(CATEGORIES, params.get('category')),
    tag: (params.get('tag') ?? '').trim(),
    channel: known(CHANNELS, (params.get('channel') ?? '').toUpperCase()),
    sort: (known(['updated', 'downloads', 'heat', 'created', 'size'], sort) || 'kind') as ModSort,
    format: known(FORMATS, params.get('format')),
  };
}

/** 改一项筛选。空的不写进地址，别的参数原样留着。 */
export function writeFilters(params: URLSearchParams, change: Partial<ModFilters>): URLSearchParams {
  const next = new URLSearchParams(params);
  for (const [key, value] of Object.entries(change)) {
    if (!value || (key === 'sort' && value === 'kind')) next.delete(key);
    else next.set(key, value);
  }
  return next;
}

/** 除了排列以外都不筛。 */
export const EVERYTHING = { q: '', category: '', tag: '', channel: '', format: '' } satisfies Partial<ModFilters>;

/** 正在只看一部分。搜索词不算。 */
export const isNarrowed = (filters: ModFilters) => Boolean(filters.category || filters.tag || filters.channel || filters.format);

const time = (value?: string | null) => (value ? Date.parse(value) || 0 : 0);

/** 最近一次更新是哪天。没有更新过的，是投稿那天；两样都没有记的是空的，官方模组都是这样。 */
export const updatedOf = (item: Pick<WorkshopModItem, 'updatedAt' | 'submittedAt'>) => [item.updatedAt, item.submittedAt].find(time) ?? '';

/** 除了搜索词以外的筛选。标签是包含就算：旧网页点“魔女审判”也会找到“魔女审判联动”。 */
export function passes(item: WorkshopModItem, filters: Omit<ModFilters, 'q' | 'sort'>): boolean {
  const tag = filters.tag.toLowerCase();
  if (filters.category && item.category !== filters.category && !item.secondaryCategories?.includes(filters.category)) return false;
  if (tag && ![...(item.tags ?? []), item.category, item.categoryLabel ?? ''].some((value) => value.toLowerCase().includes(tag))) return false;
  if (filters.channel === 'PC' ? !PC.some((channel) => modSupportsChannelFilter(item, channel)) : !modSupportsChannelFilter(item, filters.channel)) return false;
  return !filters.format || item.installKind === filters.format;
}

/** 只看一类。category 是它在工坊里的名字，空的就是全部。 */
export const ofType = <T extends { item: WorkshopModItem }>(mods: readonly T[], category: string): T[] => mods.filter((mod) => passes(mod.item, { ...EVERYTHING, category }));

/** 四类各有几个，一共几个。 */
export type Counts = Readonly<Record<TypeId | 'all', number>>;

export const countTypes = (mods: readonly { item: WorkshopModItem }[]) =>
  Object.fromEntries([['all', mods.length], ...TYPES.map((type) => [type.id, ofType(mods, type.category).length])]) as Counts;

type Order = (a: WorkshopModItem, b: WorkshopModItem) => number;

const byDownloads: Order = (a, b) => (b.downloads ?? 0) - (a.downloads ?? 0) || a.name.localeCompare(b.name, 'zh-CN');

/** 按选的办法排。kind（按类别）由清单自己分组，组里按下载次数。 */
export const ORDERS: Record<ModSort, Order> = {
  kind: byDownloads,
  updated: (a, b) => time(updatedOf(b)) - time(updatedOf(a)) || byDownloads(a, b),
  downloads: byDownloads,
  heat: compareModsByHeat,
  created: (a, b) => time(b.submittedAt) - time(a.submittedAt) || byDownloads(a, b),
  size: (a, b) => a.sizeBytes - b.sizeBytes || byDownloads(a, b),
};
