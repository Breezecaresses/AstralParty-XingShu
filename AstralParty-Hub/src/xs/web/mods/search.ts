import { asPinyin, spotPinyin } from './pinyin.ts';
import { CHARACTERS } from './words.ts';

/**
 * 找模组。说法和名字里有的排最前，其次是别的叫法、一句话说明、作者和标签，最后才是长介绍。
 * 几个词用空格隔开时，每个词都要找得到。只打了拼音（包括输入法里还没选字的时候）也能找。
 */
export interface Searchable {
  name: string;
  /** 填进那句话里的说法：“队友的手牌”。 */
  say?: string;
  /** 玩家可能会用的别的叫法，只用来找，不显示。 */
  alt?: readonly string[];
  brief: string;
  author: string;
  tags: readonly string[];
  /** 类别叫什么，比如“角色皮肤”。 */
  kindName: string;
  description: string;
  /** 编号和地址里的短名，方便照着编号找。 */
  ids: readonly string[];
  downloads: number;
}

export interface Found<T> {
  item: T;
  /** 对得上几分。下面每一步给的都是分数，0 是没对上。 */
  score: number;
}

/** 比较之前都先整理成一样的写法。不断行的连字符也算连字符。 */
const normalize = (text: string) => text.normalize('NFKC').toLowerCase().replace(/[\u2010\u2011]/gu, '-').trim();

/** 开头就是它的，分高一点。 */
function begins(text: string, word: string, start: number, middle: number): number {
  const at = normalize(text).indexOf(word);
  return at < 0 ? 0 : at ? middle : start;
}

/** 多打、少打一个“的”也找得到：“队友手牌”对得上“队友的手牌”。 */
function loosely(text: string, word: string): boolean {
  const bare = word.replace(/的/gu, '');
  return Array.from(bare).length > 1 && normalize(text).replace(/的/gu, '').includes(bare);
}

/** 编号整个一样，或者其中一段一样：“misaki-jp-collab”打 misaki 就找得到。 */
function isId(id: string, word: string): boolean {
  const clean = normalize(id);
  return clean === word || clean.split('-').includes(word);
}

function matchWord(item: Searchable, word: string): number {
  const has = (text: string) => normalize(text).includes(word);
  const say = item.say ?? '';
  const alt = (item.alt ?? []).map(normalize);
  const near = Math.max(
    begins(say, word, 7, 6.6),
    loosely(say, word) ? 6.2 : 0,
    begins(item.name, word, 6, 5),
    alt.includes(word) ? 5.6 : 0,
    alt.some((other) => other.includes(word)) ? 4.6 : 0,
    alt.some((other) => other.length > 2 && word.includes(other)) ? 4.4 : 0,
    has(item.brief) ? 4 : 0,
    has(item.author) || has(item.kindName) || item.tags.some(has) || item.ids.some((id) => isId(id, word)) ? 3 : 0,
  );
  return near || (has(item.description) ? 1 : 0);
}

/** 按拼音找时，长介绍不找：字太多，什么都对得上。 */
function matchPinyin(item: Searchable, letters: string): number {
  const at = (text: string, start: number, middle: number) => {
    const span = spotPinyin(text, letters);
    return span ? (span[0] ? middle : start) : 0;
  };
  const reads = (text: string) => spotPinyin(text, letters, false) !== null;
  const near = Math.max(at(item.say ?? '', 5.7, 5.4), at(item.name, 4.6, 4.4), letters.length > 2 && (item.alt ?? []).some(reads) ? 4.2 : 0);
  if (near || letters.length < 4) return near;
  if (reads(item.kindName)) return 3.6;
  if (reads(item.brief)) return 3.4;
  return [item.author, ...item.tags].some(reads) ? 2.4 : 0;
}

/** 几个词都要找得到才算，分数取平均。 */
function matchEvery<T>(words: readonly T[], find: (word: T) => number): number {
  let total = 0;
  for (const word of words) {
    const score = find(word);
    if (!score) return 0;
    total += score;
  }
  return words.length ? total / words.length : 0;
}

/** 在汉字和字母交界的地方断开：“怪物lu'xian”是“怪物”和“lu'xian”。刚打了一个字母的，先不算。 */
const halves = (query: string) =>
  normalize(query)
    .replace(/(\p{Script=Han})[a-z]$/u, '$1')
    .replace(/(\p{Script=Han})(?=[a-z])/gu, '$1 ')
    .replace(/([a-z'’])(?=\p{Script=Han})/gu, '$1 ')
    .split(/\s+/u)
    .filter(Boolean);

/** 一次查询只拆一次词。纯汉字按拼音再拆一遍仍是原来的词，未命中也不用重读介绍。 */
function matcher(query: string) {
  const words = normalize(query).split(/\s+/u).filter(Boolean);
  const letters = asPinyin(query);
  const mixed = letters || /^[\p{Script=Han}\s]+$/u.test(query) ? [] : halves(query);
  return (item: Searchable): number => {
    const direct = matchEvery(words, (word) => matchWord(item, word));
    if (letters) return Math.max(direct, matchPinyin(item, letters));
    // 输入法里前半句选好了字、后半句还是拼音：汉字照汉字找，字母按拼音找。长介绍里碰巧有这几个字母的不算。
    return direct || matchEvery(mixed, (word) => {
      const sound = asPinyin(word);
      const found = matchWord(item, word);
      return sound ? Math.max(found > 1 ? found : 0, matchPinyin(item, sound)) : found;
    });
  };
}

/** 整句话打进来的，去掉“我想看到”“换掉”这类开头和“的模组”“吗”这类结尾，留下要找的东西。 */
export function coreOf(query: string, mods = true): string {
  return normalize(query)
    .replace(/[\s，。、！？!?,.]/gu, '')
    .replace(/^(吉星派对里?|我|想要?|要|请|帮我|能不能|怎么样?|如何|可以|有没有|让|把)+/u, '')
    .replace(/^(看清|看到|看见|看看|算准|省去|换掉|换成|换个|换上|查到|查看|查询|知道|显示|自动|看|算|换|查)+/u, '')
    .replace(mods ? /(的?(模组|mods?|插件)|吗|呢|啊)+$/u : /(吗|呢|啊)+$/u, '')
    .replace(/^的/u, '');
}

/** 去掉开头以后只剩这几个词的，问的是怎么用工坊，不是在找哪个模组：“怎么安装”。 */
const HOW = /^(?:安?装|下载|使用|卸载)$/u;

/** 只对汉字：两个字母的组合到处都有，什么英文词都能对上一半。 */
const pairs = (text: string) => {
  const chars = Array.from(text);
  return chars.slice(1).map((char, i) => chars[i] + char).filter((pair) => /^\p{Script=Han}{2}$/u.test(pair));
};

/** 意思相近：两个字两个字地对，至少对上一半。名字和说法里就有的排前面。 */
function resemble(item: Searchable, wanted: readonly string[]): number {
  const share = (texts: readonly string[]) => {
    const all = texts.map(normalize).join(' ');
    return wanted.filter((pair) => all.includes(pair)).length / wanted.length;
  };
  const title = [item.say ?? '', item.name];
  const whole = share([...title, ...(item.alt ?? []), item.brief]);
  return whole >= 0.5 ? whole + share(title) : 0;
}

/**
 * 找到的，最对得上的在前。
 *
 * 先照原样找。只在别的叫法、说明里沾了边的，再当成一整句话找一遍，两次的放在一起排。
 * 都没有：“凛的皮肤”拆成“凛”和“皮肤”，两样都要对上；还没有，才找意思相近的。
 * 找的不是模组的（Bot 页的指令），mods 写 false：“趴mod”结尾的“mod”也要拿去找。
 */
export function findAll<T extends Searchable>(items: readonly T[], query: string, mods = true): Found<T>[] {
  const rank = (scores: Found<T>[]) =>
    scores.filter((found) => found.score > 0).sort((a, b) => b.score - a.score || b.item.downloads - a.item.downloads);
  const scoreAll = (find: (item: T) => number) => items.map((item) => ({ item, score: find(item) }));

  const asked = normalize(query);
  if (!asked) return [];
  // 结尾的“模组”“mod”不拿去找：“皮肤mod”找的是皮肤。只打了“模组”的，每一个都是。
  const wanted = mods ? asked.replace(/(^|[^a-z])的?(?:模组|mods?|插件)$/u, '$1').trim() : asked;
  if (!wanted) return rank(scoreAll(() => 1));
  const scores = scoreAll(matcher(wanted));
  if (scores.some(({ score }) => score >= 5)) return rank(scores);

  const core = coreOf(wanted, mods);
  if (!core || (core !== wanted && HOW.test(core))) return rank(scores);
  if (core !== wanted) {
    // 只剩一个字的，要在名字、说法或别的叫法里：说明里什么字都有。
    const least = Array.from(core).length > 1 ? 0 : 4;
    const cleaned = matcher(core);
    for (const found of scores) {
      const score = cleaned(found.item);
      if (score > least) found.score = Math.max(found.score, score);
    }
  }
  const found = rank(scores);
  if (found.length) return found;

  const parts = core.split('的').filter(Boolean);
  if (parts.length > 1) {
    const checks = parts.map(matcher);
    const every = rank(scoreAll((item) => matchEvery(checks, (check) => check(item))));
    // 指明了是哪个角色的，没有就是没有，不拿别的角色的来凑。
    if (every.length || CHARACTERS.some((one) => normalize(one) === parts[0])) return every;
  }
  const wantedPairs = pairs(core);
  return wantedPairs.length < 2 ? [] : rank(scoreAll((item) => resemble(item, wantedPairs)));
}

export const searchMods = <T extends Searchable>(items: readonly T[], query: string, mods = true): T[] => findAll(items, query, mods).map((found) => found.item);
