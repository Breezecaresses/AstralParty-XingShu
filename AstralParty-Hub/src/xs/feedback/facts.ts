import type {
  ModWishItem,
  PlatformAccountSnapshot,
  PluginFeedbackItem,
  PluginFeedbackKind,
  PluginFeedbackPlatform,
  PluginFeedbackStatus,
} from '../../shared/platformAccountClient';
import type { FeedbackSeed } from '../../shared/feedbackLink';
import { WISH_STATUSES } from '../web/wishes/facts.ts';

/** 问题反馈里要算的、要写的字，网页和启动器用同一份。只有计算，好写测试。 */

export const FB_KINDS: readonly PluginFeedbackKind[] = ['bug', 'crash', 'compat', 'ux', 'other'];
export const FB_PLATFORMS: readonly PluginFeedbackPlatform[] = ['pc', 'android', 'web', 'both'];
export const FB_STATUSES: readonly PluginFeedbackStatus[] = ['open', 'investigating', 'resolved', 'closed'];

export const SYSTEM_TARGETS = [
  { id: 'system.launcher', zh: '星枢启动器', en: 'XingShu Launcher' },
  { id: 'system.runtime', zh: '星枢插件（游戏里的）', en: 'XingShu plugin (in the game)' },
  { id: 'system.workshop', zh: '星枢网页', en: 'XingShu website' },
] as const;

export const LIMITS = {
  title: { least: 3, most: 80 },
  detail: { least: 6, most: 1500 },
  version: { most: 48 },
  contact: { most: 64 },
  name: { most: 24 },
} as const;

export function fbKindName(kind: PluginFeedbackKind, zh: boolean): string {
  const map: Record<PluginFeedbackKind, [string, string]> = {
    bug: ['功能异常', 'Bug'],
    crash: ['闪退报错', 'Crash'],
    compat: ['不兼容', 'Incompatible'],
    ux: ['使用不便', 'Usability'],
    other: ['其他', 'Other'],
  };
  return map[kind][zh ? 0 : 1];
}

export function fbPlatformName(plat: PluginFeedbackPlatform, zh: boolean): string {
  const map: Record<PluginFeedbackPlatform, [string, string]> = {
    pc: ['电脑', 'PC'],
    android: ['安卓手机', 'Android'],
    web: ['网页', 'Website'],
    both: ['电脑和手机', 'Both'],
  };
  return map[plat][zh ? 0 : 1];
}

export function fbStatusName(status: PluginFeedbackStatus, zh: boolean): string {
  const map: Record<PluginFeedbackStatus, [string, string]> = {
    open: ['待处理', 'Open'],
    investigating: ['排查中', 'Investigating'],
    resolved: ['已修复', 'Fixed'],
    closed: ['已关闭', 'Closed'],
  };
  return map[status][zh ? 0 : 1];
}

export function fbLeadOf(counts: Record<string, number> | undefined, zh: boolean): string {
  const all = counts?.all ?? 0;
  const open = (counts?.open ?? 0) + (counts?.investigating ?? 0);
  const resolved = counts?.resolved ?? 0;
  if (!all) {
    return zh
      ? '不登录也可以写，处理进度和官方回复会显示在这一页。'
      : 'You can write without signing in. Progress and replies show up on this page.';
  }
  if (zh) {
    const parts = [`共收到 ${all} 条反馈`];
    if (open > 0) parts.push(`${open} 条尚未解决`);
    if (resolved > 0) parts.push(`${resolved} 条已修复`);
    return `${parts.join('，')}。遇到同样的问题，点一下“我也是”即可。`;
  }
  return `${all} received, ${open} still open, ${resolved} fixed. If you have the same problem, click “Me too”.`;
}

export interface FeedbackDraft {
  kind: PluginFeedbackKind;
  platform: PluginFeedbackPlatform;
  targetModId: string;
  targetModName: string;
  appVersion: string;
  title: string;
  detail: string;
  contact: string;
}

export const EMPTY_FEEDBACK: FeedbackDraft = {
  kind: 'bug',
  platform: 'pc',
  targetModId: '',
  targetModName: '',
  appVersion: '',
  title: '',
  detail: '',
  contact: '',
};

export function fbTroublesOf(draft: FeedbackDraft, zh: boolean): Partial<Record<keyof FeedbackDraft, string>> {
  const out: Partial<Record<keyof FeedbackDraft, string>> = {};
  const t = draft.title.trim();
  const d = draft.detail.trim();
  if (t.length < LIMITS.title.least) out.title = zh ? `至少写 ${LIMITS.title.least} 个字。` : `Write at least ${LIMITS.title.least} characters.`;
  else if (t.length > LIMITS.title.most) out.title = zh ? `最多 ${LIMITS.title.most} 个字。` : `At most ${LIMITS.title.most} characters.`;
  if (d.length < LIMITS.detail.least) out.detail = zh ? `至少写 ${LIMITS.detail.least} 个字说明怎么出现的。` : `Describe the issue in at least ${LIMITS.detail.least} characters.`;
  else if (d.length > LIMITS.detail.most) out.detail = zh ? `最多 ${LIMITS.detail.most} 个字。` : `At most ${LIMITS.detail.most} characters.`;
  if (draft.appVersion.trim().length > LIMITS.version.most) out.appVersion = zh ? `最多 ${LIMITS.version.most} 个字。` : `At most ${LIMITS.version.most} characters.`;
  if (draft.contact.trim().length > LIMITS.contact.most) out.contact = zh ? `最多 ${LIMITS.contact.most} 个字。` : `At most ${LIMITS.contact.most} characters.`;
  return out;
}

/* -- 写反馈：带来的、相似的 -- */

/**
 * 把启动器、游戏带来的填进草稿。草稿里自己写过、选过的不动：模组空着才填，类型和在哪里还是一开始的样子才换。
 * 版本没有自己改过（ownVersion）的，每次都换成新读到的：写到一半去更新了插件，回来不能还是旧的。
 */
export function seeded(draft: FeedbackDraft, seed: FeedbackSeed, modName: string, ownVersion = false): FeedbackDraft {
  const fresh = !draft.targetModId && seed.mod;
  return {
    ...draft,
    kind: (draft.kind === EMPTY_FEEDBACK.kind && seed.kind) || draft.kind,
    platform: (draft.platform === EMPTY_FEEDBACK.platform && seed.platform) || draft.platform,
    targetModId: fresh || draft.targetModId,
    targetModName: fresh ? modName : draft.targetModName,
    appVersion: ownVersion ? draft.appVersion : (seed.version ?? ''),
  };
}

/**
 * 按标题找相似的反馈时，依次用哪几个词去找：先整句；没有结果再用标点隔开的最长一段。
 * 服务器是整句对还是拆开对，仓库里看不到，所以两种都试。中文里的空格也算隔开，英文的空格不算，不然只剩一个单词。
 */
export function alikeQueries(title: string): string[] {
  const whole = title.trim();
  if (whole.length < LIMITS.title.least) return [];
  const parts = whole.split(/\p{Script=Han}/u.test(whole) ? /[\p{P}\p{S}\s]+/u : /[\p{P}\p{S}]+/u).map((part) => part.trim());
  const longest = parts.reduce((best, part) => (part.length > best.length ? part : best), '');
  return longest !== whole && longest.length >= LIMITS.title.least ? [whole, longest] : [whole];
}

/* -- 提交了，说不准有没有收下 -- */

/** 答复没有收到，还是服务器明确说了不行。没有状态码的是超时、断线；502、504 这些是中间转交的那一层报的。 */
export function mayHaveSent(reason: unknown): boolean {
  const { status, answered } = (reason ?? {}) as { status?: number; answered?: number };
  const gateway = (code: number) => code === 502 || code === 504 || code >= 520;
  if (status) return gateway(status);
  return !answered || answered < 400 || gateway(answered);
}

/** 两边的时钟会差一点，差得更多就当作不是刚写的。单位是秒。 */
const CLOCK = 120;

/**
 * 从清单里认出自己刚写的那一条，拿不准的一律不认：认错了，这个人写的就真的丢了。
 * canDelete 是服务器说这一条归自己管；管理员谁写的都能删，所以还要对上 UID。时间单位是秒。
 */
export function justSent(
  items: readonly PluginFeedbackItem[],
  sent: Pick<PluginFeedbackItem, 'title' | 'detail' | 'kind' | 'platform'>,
  { since, now, uid }: { since: number; now: number; uid: number | null },
): PluginFeedbackItem | undefined {
  return items.find((item) =>
    item.title.trim() === sent.title.trim() && item.detail.trim() === sent.detail.trim()
    && item.kind === sent.kind && item.platform === sent.platform
    && item.createdAt >= since - CLOCK && item.createdAt <= now + CLOCK
    && item.canDelete && (item.canManage || item.authorUid !== null ? uid !== null && item.authorUid === uid : true));
}

/* -- 我提交的 -- */

/** 能记下来看进展的一条：反馈，或者许愿。 */
export type Told = PluginFeedbackItem | ModWishItem;

/** 自己写过的一条，记在这台设备上的样子。status 和 repliedAt 是最近一次读到的，seen 开头的是自己上次看到的。 */
export interface Mine<T extends Told = PluginFeedbackItem> {
  id: string;
  title: string;
  at: number;
  status: T['status'];
  repliedAt: number;
  seenStatus: T['status'];
  seenReply: number;
}

type AnyMine = Mine<Told>;

export const MINE_MOST = 20;

/** 官方有了新回复，或者进度变了，自己还没有看过。 */
export const hasNews = (mine: AnyMine) => mine.status !== mine.seenStatus || mine.repliedAt > mine.seenReply;

/** 没看过的是官方回复，还是只有进度变了；没有就是空的。 */
export type News = '' | 'step' | 'reply';
export const newsOf = (list: readonly AnyMine[]): News =>
  list.some((mine) => mine.repliedAt > mine.seenReply) ? 'reply' : list.some(hasNews) ? 'step' : '';

const DONE: ReadonlyArray<Told['status']> = ['resolved', 'closed', 'shipped', 'declined'];
/** 已经了结的，多半不会再变。 */
export const isDone = (mine: Pick<AnyMine, 'status'>) => DONE.includes(mine.status);

/** 已经了结、也看过了的：不用一条一条去问，点开时再读。 */
export const settled = (mine: AnyMine) => isDone(mine) && !hasNews(mine);

const when = (value: unknown) => (typeof value === 'number' && Number.isFinite(value) ? value : 0);
const STEPS: ReadonlyArray<Told['status']> = [...FB_STATUSES, ...WISH_STATUSES];
/** 反馈和许愿各记各的，不会混在一起，所以认得出是哪一种进度就行。 */
const step = <S extends Told['status']>(value: unknown, otherwise: S) => (STEPS.find((one) => one === value) ?? otherwise) as S;

type State<T extends Told = Told> = Pick<T, 'status' | 'repliedAt'>;
/** 记下来的样子。和 keptMine 读出来的一样：认不出来的进度、空的时间要是照原样记，读回来就对不上了。 */
const stateOf = <T extends Told>({ status, repliedAt }: State<T>): State<T> => ({ status: step<T['status']>(status, 'open'), repliedAt: when(repliedAt) });

/** 手上的完整内容是不是记着的那个样子。对不上就是旧的：别处已经读到了新的。 */
export function fits(item: State, mine: AnyMine): boolean {
  const { status, repliedAt } = stateOf(item);
  return status === mine.status && repliedAt === mine.repliedAt;
}

/** 几份完整内容里不旧的那一份，都旧了就是空的，不能拿旧的画。 */
export const freshItem = <T extends Told>(mine: Mine<T>, ...items: ReadonlyArray<T | null | undefined>): T | null =>
  items.find((item) => item && fits(item, mine)) ?? null;

/** 自己写的记在谁名下。没有登录的记在 guest 名下；有登录凭据、账号却没有读到时，不知道是谁，不能当成没有登录。 */
export const whoOf = ({ loaded, token, user }: Pick<PlatformAccountSnapshot, 'loaded' | 'token' | 'user'>): string | null =>
  !loaded || (token && !user) ? null : String(user?.id ?? 'guest');

/** 读出存着的那一份。存的东西可能被改过、只剩半截，认不出来的不要。 */
export function keptMine<T extends Told = PluginFeedbackItem>(text: string | null): Mine<T>[] {
  let raw: unknown;
  try {
    raw = JSON.parse(text ?? '');
  } catch {
    return [];
  }
  if (!Array.isArray(raw)) return [];
  const out: Mine<T>[] = [];
  for (const one of raw as Partial<Mine<T>>[]) {
    if (!one || typeof one.id !== 'string' || !one.id || typeof one.title !== 'string' || out.some(({ id }) => id === one.id)) continue;
    const status = step<T['status']>(one.status, 'open');
    const repliedAt = when(one.repliedAt);
    out.push({ id: one.id, title: one.title, at: when(one.at), status, repliedAt, seenStatus: step(one.seenStatus, status), seenReply: when(one.seenReply) });
  }
  return out.slice(0, MINE_MOST);
}

type Read<T extends Told> = Pick<T, 'id' | 'title' | 'createdAt' | 'status' | 'repliedAt'>;

/** 刚写好一条：放在最前面，最多留二十条。 */
export function withMine<T extends Told>(list: readonly Mine<T>[], item: Read<T>): Mine<T>[] {
  const { id, title, createdAt } = item;
  const { status, repliedAt } = stateOf<T>(item);
  const mine = { id, title, at: createdAt, status, repliedAt, seenStatus: status, seenReply: repliedAt };
  return [mine, ...list.filter((one) => one.id !== id)].slice(0, MINE_MOST);
}

/** 读到了最新的：换上新的标题和进度，看过没有不变。不是自己写的不管；什么都没变时原样还回来，不用再存。 */
export function mergedMine<T extends Told>(list: readonly Mine<T>[], items: readonly Read<T>[]): readonly Mine<T>[] {
  let changed = false;
  const next = list.map((mine) => {
    const item = items.find(({ id }) => id === mine.id);
    if (!item || (item.title === mine.title && fits(item, mine))) return mine;
    changed = true;
    return { ...mine, title: item.title, ...stateOf<T>(item) };
  });
  return changed ? next : list;
}

/** 第一次在这台设备上认出来的，这么久以内有过动静才提醒：很久以前的多半早就在别处看过了。单位是秒。 */
const RECENT = 14 * 86_400;

/**
 * 读到的里面，这个账号在网页、别的设备上写的也认出来，按写的先后排好。uid 是账号的 UID，没有登录时是空的。
 * 新的回复和进度当作还没有看过。没有多出来的，原样还回来。
 */
export function foundMine<T extends Told>(
  list: readonly Mine<T>[],
  items: ReadonlyArray<Read<T> & Pick<T, 'authorUid'>>,
  uid: number | null,
  now = Date.now() / 1000,
): readonly Mine<T>[] {
  if (uid === null) return list;
  const extra = items.filter(({ id, authorUid }) => authorUid === uid && !list.some((one) => one.id === id)).map((item): Mine<T> => {
    const [mine] = withMine<T>([], item);
    return now - Math.max(mine.at, mine.repliedAt) < RECENT ? { ...mine, seenStatus: 'open', seenReply: 0 } : mine;
  });
  if (!extra.length) return list;
  const next = [...list, ...extra].sort((a, b) => b.at - a.at).slice(0, MINE_MOST);
  return extra.some((one) => next.includes(one)) ? next : list;
}

/** 这一条看过了。看的是旧的（和记着的对不上）不算，不然新回复还没有看到，提醒就没了。 */
export const seenMine = <T extends Told>(list: readonly Mine<T>[], item: Pick<T, 'id' | 'status' | 'repliedAt'>): readonly Mine<T>[] =>
  list.some((mine) => mine.id === item.id && hasNews(mine) && fits(item, mine))
    ? list.map((mine) => (mine.id === item.id ? { ...mine, seenStatus: mine.status, seenReply: mine.repliedAt } : mine))
    : list;

export const pagesOf = (total: number, pageSize: number) => Math.max(1, Math.ceil(total / Math.max(1, pageSize)) || 1);
