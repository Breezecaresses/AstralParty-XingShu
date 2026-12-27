import { getLauncherModuleMeta } from '../../../pages/launcher/launcherModMeta';
import { workshopAssetUrl, type WorkshopModItem } from '../../../shared/workshopClient';
import { webApiBaseUrl } from '../../../shared/runtime';
import { modGroups, nameParts, shortBrief } from '../../launcher/modCopy';
import { cardName, firstSentence, headAndSub, plainText, tidyName } from './names';
import type { Searchable } from './search';
import { TYPES } from './types';
import { isOfficial, modWords, officialEn } from './words';

/** 模组分七组：官方的四组和启动器一样，另外三组是工坊里的大类。 */
export type ModKind = 'info' | 'combat' | 'utility' | 'media' | 'skin' | 'card' | 'voice';

export function kindName(kind: ModKind, zh: boolean): string {
  if (kind === 'skin') return zh ? '角色皮肤' : 'Skins';
  if (kind === 'card') return zh ? '卡牌替换' : 'Cards';
  if (kind === 'voice') return zh ? '声音' : 'Sounds';
  return modGroups(zh).find((group) => group.id === kind)?.label ?? '';
}

export interface WebMod extends Searchable {
  item: WorkshopModItem;
  id: string;
  /** 介绍页的地址。 */
  to: string;
  /** 接在“吉星派对里，”后面的半句：“看清队友的手牌”。 */
  say: string;
  /** 格子里的名字，一行或两行。 */
  tile: readonly string[];
  /** 名字和补充：“黑旗袍（失控凤凰）”和“姬梦枫原皮与赛季皮全量整合包”，“橘雪梨替换侦探”和“魔女审判”。 */
  head: string;
  sub: string;
  /** 单独看也分得清是哪一个的短名字。作者起的原名在 item.name（英文界面里官方模组另有英文名）。 */
  title: string;
  kind: ModKind;
  official: boolean;
  /** 含有代码，要提醒。 */
  code: boolean;
  /** 社区模组的封面。官方模组一律用自己的图形，不用封面。 */
  cover: string;
  /** 正文，去掉了开头的“原作者”。 */
  text: string;
}

/** 工坊给官方模组标的分类，换成启动器里的那几组。 */
const TAGGED = new Map<string, ModKind>([['战术推演', 'combat'], ['操作与画面', 'media'], ['快捷与娱乐', 'utility']]);

/**
 * 官方模组在哪一组，听启动器的。它的表里没有登记的（作者新加的），也会答“局内信息”，这时看工坊标的分类。
 * “选人地图提示”两边写得不一样，照启动器的。
 */
function officialKind({ id, tags }: WorkshopModItem): ModKind {
  const { group } = getLauncherModuleMeta(id);
  if (group !== 'info' || id === 'xingshu.launcher.select-map-name') return group;
  return tags?.map((tag) => TAGGED.get(tag)).find(Boolean) ?? group;
}

function kindOf(item: WorkshopModItem): ModKind {
  if (isOfficial(item.id)) return officialKind(item);
  if (item.category === 'skin') return 'skin';
  if (item.category === 'card') return 'card';
  if (item.category === 'voice_vfx') return 'voice';
  return 'utility';
}

/** 名字整理以后变得一样的（只差版本号，或者“by 某某”），照作者起的原名写，才分得清。 */
export function tellApart(mods: readonly WebMod[]): readonly WebMod[] {
  const times = new Map<string, number>();
  for (const { title } of mods) times.set(title, (times.get(title) ?? 0) + 1);
  return mods.map((mod) => (mod.official || times.get(mod.title) === 1 ? mod : { ...mod, title: mod.item.name, head: mod.item.name, sub: '' }));
}

// 只用于公开清单中按内容复用的条目。页面离开或条目替换后，旧条目可被回收。
const labels = new WeakMap<WorkshopModItem, { zh: boolean; base: string; mod: WebMod }>();

export function ringLabels(items: readonly WorkshopModItem[], zh: boolean): readonly WebMod[] {
  const base = webApiBaseUrl();
  const mods = items.map((item) => {
    const last = labels.get(item);
    if (last && last.zh === zh && last.base === base) return last.mod;
    const mod = toWebMod(item, zh);
    labels.set(item, { zh, base, mod });
    return mod;
  });
  // 同名消歧依赖当前完整清单，缓存中只放原来的短名字。
  return tellApart(mods);
}

export function toWebMod(item: WorkshopModItem, zh: boolean): WebMod {
  const official = isOfficial(item.id);
  const kind = kindOf(item);
  const { description } = item;
  const text = plainText(description, item.author);
  // “.xspkg”这种是文件格式，不是给玩家看的标签。
  const tags = (item.tags ?? []).filter((tag) => !tag.startsWith('.'));
  const said = firstSentence(description, item.author);
  const known = (!zh && officialEn(item.id)) || item.name;
  const worded = { id: item.id, name: item.name, kind, tags, brief: official ? shortBrief({ id: item.id, brief: said }, zh) : said };
  const { say, alt, brief, tile } = modWords(worded, zh, nameParts(item));
  const name = official ? known : tidyName(item.name);
  const title = official ? known : cardName(item.name);
  const { head, sub } = official ? { head: known, sub: '' } : headAndSub(name);
  // 首页的四个按钮上写的是什么，就搜得到什么。同时算两类的，两个都给。
  const types = TYPES.filter(({ category }) => item.category === category || item.secondaryCategories?.includes(category)).flatMap((type) => [type.zh, type.en]);
  return {
    say,
    // 格子里、清单里写的和作者起的原名，照着打都要找得到。
    alt: [...new Set([...alt, ...types, tile.join(''), title, item.name])].filter((text) => text !== name),
    brief,
    tile,
    head,
    sub,
    title,
    item,
    id: item.id,
    ids: [item.id, item.slug ?? ''],
    to: `/mod/${encodeURIComponent(item.slug || item.id)}`,
    name,
    kind,
    kindName: kindName(kind, zh),
    author: official && !zh ? 'XingShu' : item.author,
    tags,
    official,
    code: Boolean(item.containsCode || item.dllFiles?.length),
    cover: official || !item.previewUrl ? '' : workshopAssetUrl(item.previewUrl),
    description,
    text,
    downloads: item.downloads ?? 0,
  };
}
