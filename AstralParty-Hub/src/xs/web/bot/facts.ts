import { BOT_EXPERIENCE_GROUPS, BOT_FAQS, type BotCategorySpec, type BotCommandItem, type BotFaqItem } from '../../../pages/workshop-atelier/botGuideData.ts';
import { searchMods, type Searchable } from '../mods/search.ts';

/**
 * Bot 页上的字和指令怎么拆、怎么找。指令和问答的内容在 botGuideData.ts 里，由写 Bot 的人维护；
 * 那边多一类、多几条，这里不用改，没有登记过的类别照它自己的名字显示。
 */

/** 指令里要自己填的地方。 */
export type Slot = 'uid' | 'own' | 'friend' | 'room' | 'code' | 'word' | 'url' | 'replay' | 'number';
export type Bit = { text: string; slot?: undefined } | { slot: Slot; text?: undefined };

const HOLES: readonly [Slot, string][] = [
  ['url', 'https?:\\/\\/\\S+|网址'],
  ['room', 'C\\d{6}'],
  ['number', '\\d+\\.\\.\\d+'],
  ['code', '\\d\\s?位码'],
  ['uid', '\\d{6,}'],
  ['friend', '@群友'],
  ['word', '关键词'],
  ['replay', '回放号'],
];
const HOLE = new RegExp(HOLES.map(([, source]) => `(${source})`).join('|'), 'gu');

/**
 * 一条指令拆成照发的字和要自己填的地方：“趴视奸1556514”是“趴视奸”加一个 UID。
 * 教程里的 UID 是别人的，照着发会绑错号、关注错人，所以不原样显示，也不让人原样复制。
 * 角色、筹码、地图的编号不到六位，本来就是要发的，照写。
 */
export function bitsOf(command: string): Bit[] {
  const bits: Bit[] = [];
  let from = 0;
  for (const found of command.matchAll(HOLE)) {
    const at = found.index ?? 0;
    if (at > from) bits.push({ text: command.slice(from, at) });
    const slot = HOLES[found.slice(1).findIndex((group) => group !== undefined)][0];
    // “uid”后面接的是自己的，“趴绑定”后面接的是授权页给的码。
    const own = slot === 'uid' && /^uid$/iu.test(command.slice(0, at));
    bits.push({ slot: own ? 'own' : slot === 'uid' && command.startsWith('趴绑定') ? 'code' : slot });
    from = at + found[0].length;
  }
  if (from < command.length) bits.push({ text: command.slice(from) });
  return bits;
}

/** 复制出去的字：到第一个要自己填的地方为止，粘贴以后接着填。整条都不用填的，then 是空的。 */
export function sendOf(command: string): { text: string; then: Slot | null } {
  const bits = bitsOf(command);
  const at = bits.findIndex((bit) => bit.slot);
  if (at < 0) return { text: command, then: null };
  return { text: bits.slice(0, at).map((bit) => bit.text).join(''), then: bits[at].slot ?? null };
}

const SLOTS: Record<Slot, { zh: string; en: string; thenZh: string; thenEn: string }> = {
  uid: { zh: 'UID', en: 'UID', thenZh: '后面接上 UID', thenEn: 'then add the UID' },
  own: { zh: '你的 UID', en: 'your UID', thenZh: '后面接上你的 UID', thenEn: 'then add your UID' },
  friend: { zh: '@ 群友', en: '@ member', thenZh: '后面 @ 一位群友', thenEn: 'then @ someone in the group' },
  room: { zh: '观战码', en: 'room code', thenZh: '后面接上观战码', thenEn: 'then add the spectating code' },
  code: { zh: '8 位码', en: '8-digit code', thenZh: '后面接上 8 位码', thenEn: 'then add the 8-digit code' },
  word: { zh: '关键词', en: 'keyword', thenZh: '后面接上关键词', thenEn: 'then add a keyword' },
  url: { zh: '网址', en: 'URL', thenZh: '后面接上网址', thenEn: 'then add a URL' },
  replay: { zh: '回放编号', en: 'replay ID', thenZh: '后面接上回放编号', thenEn: 'then add the replay ID' },
  number: { zh: '1 到 9', en: '1 to 9', thenZh: '后面写 1 到 9，1 是倒数第 2 局', thenEn: 'then add 1 to 9 (1 is the second latest match)' },
};
export const slotName = (slot: Slot, zh: boolean) => (zh ? SLOTS[slot].zh : SLOTS[slot].en);

/** 复制好以后说的话。 */
export function copiedSaid(command: string, zh: boolean): string {
  const { text, then } = sendOf(command);
  const bits = bitsOf(command);
  // 第一个要填的地方后面还有别的：“趴开黑 UID UID”“查询UID? UID 图片”。
  const more = bits.findIndex((bit) => bit.slot) < bits.length - 1;
  const next = then && (more ? (zh ? '，后面照着写完' : ', then finish it as shown') : zh ? `，${SLOTS[then].thenZh}` : `, ${SLOTS[then].thenEn}`);
  return zh ? `已复制“${text.trim()}”${next ?? ''}。` : `Copied “${text.trim()}”${next ?? ''}.`;
}

/** 读屏软件念的整条指令：“趴视奸，UID”。 */
export const spoken = (command: string, zh: boolean) =>
  bitsOf(command).map((bit) => (bit.slot ? ` ${slotName(bit.slot, zh)} ` : bit.text)).join('').replace(/\s+/gu, ' ').trim();

/** 名字一栏里写着几条的，拆开：“趴手牌 / 趴筹码 / 趴数据”。开头的斜杠是指令自己的。 */
export const namesOf = (command: string) => command.split(/\s+[/·]\s+/u).filter(Boolean);

/** 读屏软件念的“怎么用”。教程例子里的号码不念。 */
export const howOf = (command: string, zh: boolean) => {
  const name = spoken(namesOf(command)[0], zh);
  return zh ? `${name} 怎么用` : `How to use ${name}`;
};

/** 画出来是不是一样：要填的地方只看是哪一种，原文里的号码不同也算一样。 */
const flat = (command: string) => bitsOf(command).map(({ text, slot }) => text ?? `[${slot}]`).join('').replace(/\s+/gu, '');
/** 还可以怎么发：和名字、示例画出来一样的不再列。 */
export function othersOf(item: BotCommandItem): string[] {
  const seen = new Set([...namesOf(item.command), ...item.examples.map(({ cmd }) => cmd)].map(flat));
  return (item.aliases ?? []).filter((alias) => !seen.has(flat(alias)) && seen.add(flat(alias)));
}

/** 教程标了可以 @ 别人，却没有一处写出来的。 */
export const canName = (item: BotCommandItem) =>
  Boolean(item.supportsAt) && ![item.command, item.details, ...(item.tips ?? []), ...(item.aliases ?? []), ...item.examples.flatMap(({ cmd, note }) => [cmd, note])].some((text) => text.includes('@'));

/** 方角引号换成和别处一样的。 */
export const quoted = (text: string) => text.replace(/「/gu, '“').replace(/」/gu, '”');

/** 正文里反引号括着的是指令，单独画。 */
export function proseOf(text: string): { text: string; code: boolean }[] {
  return quoted(text)
    .replace(/\*\*/gu, '')
    .split('`')
    .map((part, i) => ({ text: part, code: i % 2 === 1 }))
    .filter((part) => part.text);
}

/** 一段说明里换了行的，一行算一段，行首的“- ”不要。 */
export const linesOf = (text: string) => text.split('\n').map((line) => proseOf(line.replace(/^\s*[-•]\s+/u, '').trim())).filter((line) => line.length);

/** 问题那一句。 */
export const questionOf = (faq: BotFaqItem) => (linesOf(faq.question)[0] ?? []).map(({ text }) => text).join('');

/* -- 类别 -- */

export type GroupGlyph = 'profile' | 'matches' | 'accounts' | 'room' | 'ranking' | 'spectator' | 'cards' | 'ball' | 'talk';

/** cell 写在格子里，lines 是那一页开头的两行大字，title 是清单的名字。 */
interface Known {
  cell: string;
  title: string;
  lines: readonly string[];
}

const GROUPS: Record<string, { glyph: GroupGlyph; zh: Known; en: Known } | undefined> = {
  profile: {
    glyph: 'profile',
    zh: { cell: '玩家资料', title: '玩家资料', lines: ['把 UID 告诉它，', '资料就出来了。'] },
    en: { cell: 'Profile', title: 'Player profiles', lines: ['Give it a UID,', 'get the profile.'] },
  },
  match: {
    glyph: 'matches',
    zh: { cell: '战绩对局', title: '战绩和正在打的局', lines: ['刚打完的那一局，', '发一句就能看。'] },
    en: { cell: 'Matches', title: 'Records and live matches', lines: ['Your last match,', 'one message away.'] },
  },
  account: {
    glyph: 'accounts',
    zh: { cell: '登录授权', title: '授权以后能用的', lines: ['授权以后，', '日常可以交给它。'] },
    en: { cell: 'Sign-in', title: 'After you authorize', lines: ['Once authorized,', 'it can do the dailies.'] },
  },
  social: {
    glyph: 'room',
    zh: { cell: '信誉车队', title: '信誉、车队和战报', lines: ['组队之前，', '先查一下信誉。'] },
    en: { cell: 'Teams', title: 'Reputation, teams and reports', lines: ['Before you team up,', 'check their record.'] },
  },
  rank: {
    glyph: 'ranking',
    zh: { cell: '排行公会', title: '排行和公会', lines: ['谁排在前面，', '问一句就知道。'] },
    en: { cell: 'Rankings', title: 'Rankings and guilds', lines: ['Who is on top?', 'Just ask.'] },
  },
  watch: {
    glyph: 'spectator',
    zh: { cell: '上线提醒', title: '关注和上线提醒', lines: ['想等的人上线了，', '它会告诉你。'] },
    en: { cell: 'Alerts', title: 'Follow players', lines: ['When they come online,', 'it tells you.'] },
  },
  catalog: {
    glyph: 'cards',
    zh: { cell: '图鉴', title: '图鉴和小游戏', lines: ['黑话听不懂，', '发给它查。'] },
    en: { cell: 'Codex', title: 'Codex and games', lines: ['Slang you don’t know?', 'Send it over.'] },
  },
  entertainment: {
    glyph: 'ball',
    zh: { cell: '娱乐', title: '运势、抽卡和点歌', lines: ['不在对局的时候，', '它也能陪你玩。'] },
    en: { cell: 'Fun', title: 'Fortunes, draws and music', lines: ['Between matches,', 'it can play too.'] },
  },
  tools: {
    glyph: 'talk',
    zh: { cell: '聊天帮助', title: '聊天和帮助', lines: ['不知道发什么，', '就发 /帮助。'] },
    en: { cell: 'Chat', title: 'Chat and help', lines: ['Not sure what to send?', 'Send /帮助.'] },
  },
};

export interface Group extends Known {
  id: string;
  glyph: GroupGlyph;
  commands: readonly BotCommandItem[];
}

/** 没登记过的类别：格子里写名字的第一段，“节日、抽奖与红包”写“节日”；大标题就写它的名字。 */
export function groupsOf(categories: readonly BotCategorySpec[], zh: boolean): Group[] {
  return categories.map(({ id, navTitle, commands }) => {
    const known = GROUPS[id];
    const words = known?.[zh ? 'zh' : 'en'] ?? { cell: navTitle.split(/[、，与和及\s]/u)[0] || navTitle, title: navTitle, lines: [navTitle] };
    return { id, glyph: known?.glyph ?? 'ball', commands, ...words };
  });
}

/** 要先做什么才能用。不用做什么的不写，只有要做的才写出来。 */
export function needOf(auth: BotCommandItem['auth'], zh: boolean): string {
  if (auth === 'login') return zh ? '需要登录授权' : 'Sign-in needed';
  if (auth === 'uid') return zh ? '需要绑定 UID' : 'UID needed';
  return '';
}

/** 还没有绑定、授权的人先要发的那一句。不用先做什么的是空的。 */
export const firstOf = (auth: BotCommandItem['auth']) => (auth === 'login' ? LOGIN : auth === 'uid' ? BIND : '');

/** 首次使用要发的几句。UID 会画成要自己填的空。 */
export const BIND = 'uid123456';
export const LOGIN = '趴登录';
export const HELP = '/帮助';

/* -- 开头那一页的“常用的几句” -- */

/**
 * 心里想的是一句话，照着找到要发的指令。教程里没有的那一条不列。
 * say 是教程的哪一个示例才答得上这句话；没有写的、教程里没有这个示例的，用指令自己的名字。
 */
const QUICK: readonly { id: string; zh: string; en: string; say?: string }[] = [
  { id: 'history', zh: '最近十局打得怎么样？', en: 'How did my last ten matches go?' },
  { id: 'live-hands', zh: '这一局大家手里有什么牌？', en: 'What is everyone holding right now?' },
  { id: 'credit', zh: '这位队友会不会中途离开？', en: 'Is this teammate likely to leave?', say: '趴信誉 1556514' },
  { id: 'fenjue', zh: '群里说的黑话是什么意思？', en: 'What does that slang mean?' },
  { id: 'rank-hero', zh: '每个角色，谁排在最前面？', en: 'Who ranks first with each character?' },
  { id: 'stalk-add', zh: '好友上线了能不能告诉我？', en: 'Can you tell me when a friend is online?' },
  { id: 'fleet', zh: '想找人一起打合作。', en: 'I want a team for co-op.' },
  { id: 'random-roll', zh: '不知道选谁上场。', en: 'I can’t decide who to play.', say: '趴随机 角色' },
];

export interface Quick {
  ask: string;
  command: BotCommandItem;
}

export const quickOf = (groups: readonly Group[], zh: boolean): Quick[] =>
  QUICK.flatMap((one) => {
    const hit = commandOf(groups, one.id)?.command;
    if (!hit) return [];
    const said = hit.examples.find(({ cmd }) => cmd === one.say)?.cmd;
    return [{ ask: zh ? one.zh : one.en, command: said ? { ...hit, command: said } : hit }];
  });

/* -- 常见问题 -- */

/** 主力交流群。 */
export const GROUP_QQ = BOT_EXPERIENCE_GROUPS[0].qq;

/** 常有人问、教程里没有写成问答的一条，由这一页补上。步骤和 JoinDialog.tsx 里的一样，改的时候一起改。 */
const JOIN: BotFaqItem = {
  id: 'faq-join',
  question: '怎么把星枢加进我的群，不用 @ 就能用？',
  answer: `先进交流群 \`${GROUP_QQ}\`，问管理员怎么把星枢加进你的群。`,
  bullets: [
    '加好以后，群主打开“群设置”里的“群机器人”，选“星枢”，打开“全量消息”。有的版本叫“机器人管理”和“获取群内全部消息”，还要打开“机器人主动在群聊内发言”。只有群主能改。',
    '在群里发 `趴手牌` 试试。不用 @ 也有回应，说明已经打开。没有打开的群，每次都要先 `@星枢`。',
  ],
};
/** 问得最多的在最前面，补的这一条接在它后面：群里没有回应，多半是没有打开全量消息。 */
export const FAQS: readonly BotFaqItem[] = [...BOT_FAQS.slice(0, 1), JOIN, ...BOT_FAQS.slice(1)];

/* -- 地址 -- */

/** 教程换版时改过编号的，左边是以前的，右边是现在的：从旧链接进来的照样找得到。以后再改，往里加一行。 */
const RENAMED = new Map([
  ['matches-summary', 'counts'],
  ['special-watch', 'stalk-special'],
  ['stalk-manage', 'stalk-list'],
  ['char-catalog', 'catalog-char'],
  ['chip-map-catalog', 'catalog-chip-map'],
  ['random-team', 'random-roll'],
  ['guess-hero', 'guess-matrix'],
  ['faq-no-reply', 'faq-noat'],
]);
const nowOf = (id: string) => RENAMED.get(id) ?? id;

export function commandOf(groups: readonly Group[], id: string): { group: Group; command: BotCommandItem } | undefined {
  for (const group of groups) {
    const command = group.commands.find((one) => one.id === nowOf(id));
    if (command) return { group, command };
  }
  return undefined;
}

/** section 是哪一格，空的是开头那一页；all 是要不要直接列出全部指令；item 是链接指着的那一条。 */
export interface Spot {
  section: string;
  all: boolean;
  item: string;
}

/**
 * 地址指着哪里：?section= 是哪一格，#cmd-编号 和 #faq-编号 是哪一条。只写了 # 的，去它在的那一格。
 * overview 是旧教程里的“指令总览”，现在是开头那一页下面的全部指令。不认识的都停在开头；
 * 问题删掉了的，去常见问题那一格。
 */
/** 旧链接 /bot?section=feedback 转到许愿反馈下的 Bot 反馈页，保留其他参数。 */
export function botFeedbackRedirectOf(search: string): string | null {
  const params = new URLSearchParams(search);
  if ((params.get('section') ?? '').trim().toLowerCase() !== 'feedback') return null;
  params.delete('section');
  const query = params.toString();
  return `/bot-feedback${query ? `?${query}` : ''}`;
}

export function spotOf(section: string | null, hash: string, groups: readonly Group[], faqs: readonly BotFaqItem[]): Spot {
  const mark = hash.replace(/^#/u, '');
  const command = mark.startsWith('cmd-') ? commandOf(groups, mark.slice(4)) : undefined;
  if (command) return { section: command.group.id, all: false, item: command.command.id };
  if (mark.startsWith('faq-')) return { section: 'faq', all: false, item: faqs.find(({ id }) => id === nowOf(mark))?.id ?? '' };
  const id = (section ?? '').trim().toLowerCase();
  const known = id === 'faq' || groups.some((group) => group.id === id);
  return { section: known ? id : '', all: id === 'overview', item: '' };
}

/* -- 找 -- */

/** 平常的说法：原文里写着前面这种字的，用后面这几个也找得到。 */
const ALSO: readonly (readonly [RegExp, readonly string[]])[] = [
  [/拔线/u, ['跑路', '逃跑', '掉线', '断线', '挂机']],
  [/没有(?:回应|回复)/u, ['没反应', '没有反应', '没回应', '没回复', '不回复', '不理我']],
  [/加进我的群/u, ['加群', '拉群', '邀请', '全量消息']],
  [/招募/u, ['组队', '找队友']],
  [/安全吗/u, ['盗号']],
];
const alsoOf = (text: string) => ALSO.flatMap(([mark, words]) => (mark.test(text) ? words : []));
/** 几种写法当成一样的：“免 @”和“免@”，“登陆”和“登录”。 */
const tidy = (text: string) => text.replace(/\s*@\s*/gu, '@').replace(/登陆/gu, '登录');

type Entry = Searchable & { command: BotCommandItem };
function entryOf(command: BotCommandItem, kindName: string): Entry {
  const examples = command.examples.map(({ cmd }) => cmd);
  // 开头那一页自己写的问法也算：照着“好友上线了”来找，要找得到。
  const asks = QUICK.flatMap(({ id, zh, en }) => (id === command.id ? [zh, en] : []));
  const description = [command.details, ...command.examples.map(({ note }) => note), ...(command.tips ?? [])].join(' ');
  return {
    command,
    name: tidy(command.command),
    alt: [...(command.aliases ?? []), ...examples, ...asks, ...alsoOf(`${command.summary} ${description}`)].map(tidy),
    brief: tidy(command.summary),
    author: '',
    tags: [],
    kindName,
    description: tidy(description),
    ids: [command.id],
    downloads: 0,
  };
}

/** 找到的指令，最对得上的在前。没有打字、只打了一个斜杠的，全部都是。 */
export function findCommands(groups: readonly Group[], query: string): BotCommandItem[] {
  const entries = groups.flatMap((group) => group.commands.map((command) => entryOf(command, group.title)));
  const word = tidy(query).replace(/^\s*\/+/u, '');
  return (word.trim() ? searchMods(entries, word, false) : entries).map(({ command }) => command);
}

export function findFaqs(faqs: readonly BotFaqItem[], query: string): BotFaqItem[] {
  if (!query.trim()) return [...faqs];
  const entries = faqs.map((faq) => ({ faq, name: tidy(faq.question), alt: alsoOf(faq.question), brief: tidy(faq.answer), author: '', tags: [], kindName: '', description: tidy((faq.bullets ?? []).join(' ')), ids: [faq.id], downloads: 0 }));
  return searchMods(entries, tidy(query), false).map(({ faq }) => faq);
}
