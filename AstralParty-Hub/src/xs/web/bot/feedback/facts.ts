import type { BotFeedbackItem, BotFeedbackKind, BotFeedbackListResponse, BotFeedbackStatus } from '../../../../shared/platformAccountClient.ts';
import { textTrouble } from '../../form/edits.ts';

/** 问题反馈里要算的、要说的。只有计算，好写测试。 */

/* -- 处理到哪一步 -- */

const STATUSES: Record<BotFeedbackStatus, readonly [zh: string, en: string]> = {
  open: ['待处理', 'Waiting'],
  investigating: ['排查中', 'Checking'],
  resolved: ['已解决', 'Solved'],
  closed: ['已关闭', 'Closed'],
};
export const STEPS = Object.keys(STATUSES) as BotFeedbackStatus[];
export const statusName = (status: BotFeedbackStatus, zh: boolean) => (STATUSES[status] ?? STATUSES.open)[zh ? 0 : 1];

/** 筛选：全部，加上有反馈的那几步。正在看的那一步没有了也留着，不然不知道自己在看什么。 */
export function filtersOf(counts: Record<string, number>, on: string): { id: '' | BotFeedbackStatus; count: number }[] {
  return [{ id: '', count: counts.all ?? 0 }, ...STEPS.map((id) => ({ id, count: counts[id] ?? 0 })).filter(({ id, count }) => count > 0 || id === on)];
}

/** 大标题下面那句：一共多少，解决了多少。还没有读到时不写数字。 */
export function leadOf(counts: Record<string, number> | undefined, zh: boolean): string {
  const how = zh ? '不登录也能写，处理的结果会写在这里。' : 'You can write without signing in. The answer shows up here.';
  const { all = 0, resolved = 0 } = counts ?? {};
  if (!all) return how;
  if (zh) return `已经收到 ${all} 条，解决了 ${resolved} 条。${how}`;
  return `${all} received, ${resolved} solved. ${how}`;
}

/* -- 哪一类 -- */

const KINDS: Record<BotFeedbackKind, readonly [zh: string, en: string]> = {
  bug: ['出了故障', 'A bug'],
  command: ['结果不对', 'Wrong answer'],
  suggestion: ['想要新功能', 'An idea'],
  other: ['其他', 'Other'],
};
export const KIND_IDS = Object.keys(KINDS) as BotFeedbackKind[];
export const kindName = (kind: BotFeedbackKind, zh: boolean) => (KINDS[kind] ?? KINDS.other)[zh ? 0 : 1];

/** 有同样的情况，按一下就加一。写建议的，说的是“也想要”。 */
export const voteName = (kind: BotFeedbackKind, zh: boolean) => (kind === 'suggestion' ? (zh ? '我也想要' : 'Me too') : zh ? '我也遇到' : 'Same here');

/* -- 写一条 -- */

export interface Draft {
  kind: BotFeedbackKind;
  title: string;
  commandRef: string;
  detail: string;
  contact: string;
}
export const EMPTY: Draft = { kind: 'bug', title: '', commandRef: '', detail: '', contact: '' };
/** 最少、最多多少个字，和服务器一样。 */
export const LIMITS = { title: { least: 3, most: 80 }, commandRef: { most: 48 }, detail: { least: 6, most: 1500 }, contact: { most: 64 } } as const;
export const NAME_MOST = 24;

/** 哪一项没有填对。都对了是空的。 */
export function troublesOf(draft: Draft, zh: boolean): Partial<Record<keyof typeof LIMITS, string>> {
  const troubles: Partial<Record<keyof typeof LIMITS, string>> = {};
  for (const key of Object.keys(LIMITS) as (keyof typeof LIMITS)[]) {
    const trouble = textTrouble(draft[key], LIMITS[key], zh);
    if (trouble) troubles[key] = trouble;
  }
  return troubles;
}

/* -- 改清单 -- */

/** 清单里的一条换成新的样子，其余不动。 */
export const swapped = (list: BotFeedbackListResponse, id: string, next: Partial<BotFeedbackItem>): BotFeedbackListResponse => ({
  ...list,
  items: list.items.map((item) => (item.id === id ? { ...item, ...next } : item)),
});

/** 一共几页。 */
export const pagesOf = (list: Pick<BotFeedbackListResponse, 'total' | 'pageSize'>) => Math.max(1, Math.ceil(list.total / (list.pageSize || PAGE)));
export const PAGE = 10;
