import type { ModKind } from './webMod.ts';

/**
 * 玩家找模组时用的四个类别：外圈上格子的颜色、首页的四个按钮、清单上面的筛选都照它。
 * 地址里写的是工坊本来的类别（?category=optimization），以前发出去的链接照样有效。
 */
export type TypeId = 'tool' | 'skin' | 'card' | 'voice';

export interface ModType {
  id: TypeId;
  /** 在工坊里叫什么。 */
  category: string;
  zh: string;
  en: string;
  /** 只看这一类时，接在“吉星派对里，”后面的半句。 */
  sayZh: string;
  sayEn: string;
}

export const TYPES: readonly ModType[] = [
  { id: 'tool', category: 'optimization', zh: '功能', en: 'Tools', sayZh: '玩得更明白。', sayEn: 'see things clearly.' },
  { id: 'skin', category: 'skin', zh: '皮肤', en: 'Skins', sayZh: '换一身皮肤。', sayEn: 'wear something new.' },
  { id: 'card', category: 'card', zh: '卡牌', en: 'Cards', sayZh: '换一副卡面。', sayEn: 'play prettier cards.' },
  { id: 'voice', category: 'voice_vfx', zh: '声音', en: 'Sounds', sayZh: '换一种声音。', sayEn: 'hear a new voice.' },
];

export const typeOf = (category: string) => TYPES.find((type) => type.category === category);

/** 一个模组的格子是什么颜色。 */
export const paintOf = (kind: ModKind): TypeId => (kind === 'skin' || kind === 'card' || kind === 'voice' ? kind : 'tool');

interface Placed {
  id: string;
  name: string;
  official: boolean;
  downloads: number;
}

const byDownloads = (a: Placed, b: Placed) => b.downloads - a.downloads || a.name.localeCompare(b.name, 'zh-CN');

/**
 * 外圈上谁挨着谁：官方的、社区做的各按下载次数排，社区的均匀地插在官方的中间，这样一眼总能看到几种颜色。
 *
 * before 是上次排好的编号。还是这些模组就照旧：下载次数一直在涨，不能每读到一份新清单，整圈就跟着换位置。
 */
export function around<T extends Placed>(mods: readonly T[], before: readonly string[] = []): T[] {
  if (before.length === mods.length) {
    const byId = new Map(mods.map((mod) => [mod.id, mod]));
    const same = before.map((id) => byId.get(id));
    if (same.every((mod): mod is T => mod !== undefined)) return same;
  }
  const own = mods.filter((mod) => mod.official).sort(byDownloads);
  const others = mods.filter((mod) => !mod.official).sort(byDownloads);
  const all: T[] = [];
  let put = 0;
  let official = 0;
  while (all.length < mods.length) {
    const due = put < others.length && ((put + 0.62) * mods.length) / others.length <= all.length + 1;
    if (!due && official < own.length) all.push(own[official++]);
    else all.push(others[put++]);
  }
  return all;
}
