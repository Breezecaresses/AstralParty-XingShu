import type { AdminCreditReportItem, AdminUsersListResponse } from '../../../shared/platformAccountClient';
import type { WorkshopArchiveFileInfo, WorkshopModItem, WorkshopVersionEntry } from '../../../shared/workshopClient';
import { formatName } from '../mods/filters.ts';

/** 管理后台里的计算和说法：身份、时间、审核一件投稿以后变成什么样、分值怎么写。没有界面，好写测试。 */

// -- 身份 -------------------------------------------------------------------------
export type RoleId = 'member' | 'creator' | 'official' | 'admin' | 'banned';

export const ROLES: ReadonlyArray<{ id: RoleId; zh: string; en: string }> = [
  { id: 'member', zh: '普通用户', en: 'Member' },
  { id: 'creator', zh: '认证创作者', en: 'Creator' },
  { id: 'official', zh: '官方', en: 'Official' },
  { id: 'admin', zh: '管理员', en: 'Admin' },
  { id: 'banned', zh: '已封禁', en: 'Banned' },
];

/** 服务器给的身份。空的、不认识的，都算普通用户。 */
export const roleOf = (role?: string | null): RoleId => ROLES.find(({ id }) => id === String(role ?? '').trim().toLowerCase())?.id ?? 'member';

export function roleName(role: string | null | undefined, zh: boolean): string {
  const one = ROLES.find(({ id }) => id === roleOf(role));
  return (zh ? one?.zh : one?.en) ?? '';
}

/** 最早的那个账号，身份谁也改不了；只有它能给别人重置密码。 */
export const FOUNDER = 1;

/** 改了一个人的身份：那一行跟着变，上面各种身份的个数也跟着变。不用重新读，那一行就不会从眼前消失。 */
export function recast(list: AdminUsersListResponse, id: string, role: RoleId): AdminUsersListResponse {
  const one = list.items.find((user) => user.id === id);
  if (!one || roleOf(one.role) === role) return list;
  const from = roleOf(one.role);
  return {
    ...list,
    items: list.items.map((user) => (user.id === id ? { ...user, role } : user)),
    roleCounts: { ...list.roleCounts, [from]: Math.max(0, (list.roleCounts[from] ?? 0) - 1), [role]: (list.roleCounts[role] ?? 0) + 1 },
  };
}

// -- 时间和数字 ---------------------------------------------------------------------
/** 服务器给的时间有秒、有毫秒、有写成字的，一律换成毫秒。空的、认不出来的是 null。 */
export function momentOf(value?: string | number | null): number | null {
  if (!value) return null;
  const n = typeof value === 'number' ? value : /^\s*\d+(?:\.\d+)?\s*$/u.test(value) ? Number(value) : NaN;
  const at = Number.isNaN(n) ? Date.parse(String(value)) : n < 1e12 ? n * 1000 : n;
  return Number.isFinite(at) && at > 0 ? at : null;
}

const two = (n: number) => String(n).padStart(2, '0');

/** 写到几点几分：“12 月 26 日 02:33”，不是今年的前面写年份。没有时间的写空的。 */
export function stampOf(value: string | number | null | undefined, zh: boolean, now = Date.now()): string {
  const ms = momentOf(value);
  if (ms === null) return '';
  const at = new Date(ms);
  const old = at.getFullYear() !== new Date(now).getFullYear();
  const clock = `${two(at.getHours())}:${two(at.getMinutes())}`;
  if (zh) return `${old ? `${at.getFullYear()} 年 ` : ''}${at.getMonth() + 1} 月 ${at.getDate()} 日 ${clock}`;
  return `${at.toLocaleDateString('en-US', { month: 'short', day: 'numeric', ...(old ? { year: 'numeric' } : {}) })}, ${clock}`;
}

export const countOf = (n?: number | null) => Number(n ?? 0).toLocaleString('en-US');

/** 占百分之几，最多一位小数。有人但不到 0.1% 的，不写成 0%。 */
export function shareOf(part: number, whole: number): string {
  if (!(part > 0) || !(whole > 0)) return '0%';
  const share = Math.round((part / whole) * 1000) / 10;
  return share < 0.1 ? '<0.1%' : `${share}%`;
}

/** 翻页的一排写哪几页：头尾和现在这一页前后各一页，中间跳过的写 0。 */
export function pagesOf(at: number, of: number): number[] {
  if (of <= 7) return Array.from({ length: Math.max(1, of) }, (_, i) => i + 1);
  const shown = [...new Set([1, at - 1, at, at + 1, of])].filter((page) => page >= 1 && page <= of).sort((a, b) => a - b);
  // 只跳过一页的，直接把那一页写出来。
  return shown.flatMap((page, i) => {
    const gap = i ? page - shown[i - 1] : 1;
    return gap === 1 ? [page] : gap === 2 ? [page - 1, page] : [0, page];
  });
}

// -- 投稿 ---------------------------------------------------------------------------
export type Action = 'approve' | 'reject' | 'unpublish' | 'restore' | 'delete';

const BECOMES: Readonly<Record<Action, string>> = { approve: 'approved', restore: 'approved', reject: 'rejected', unpublish: 'unpublished', delete: 'deleted' };

export const STATES: ReadonlyArray<{ id: string; zh: string; en: string }> = [
  { id: 'pending', zh: '待审核', en: 'Waiting' },
  { id: 'approved', zh: '已通过', en: 'Approved' },
  { id: 'rejected', zh: '已驳回', en: 'Rejected' },
  { id: 'unpublished', zh: '已下架', en: 'Taken down' },
  { id: 'deleted', zh: '已删除', en: 'Deleted' },
];

export function stateName(status: string | undefined, zh: boolean): string {
  const one = STATES.find(({ id }) => id === (status || 'approved'));
  return one ? (zh ? one.zh : one.en) : status ?? '';
}

/** 等着审核的新版本。 */
export const waitingOf = (item: WorkshopModItem): WorkshopVersionEntry[] => (item.versions ?? []).filter((version) => version.reviewStatus === 'pending' && version.id);

type Packed = Pick<WorkshopModItem, 'containsCode' | 'dllFiles' | 'archiveFiles'>;

/** 包里的文件。旧的投稿没有全部的清单，只列得出代码文件。要当心的排在最前，其次是代码，其余照原来的先后。 */
export function filesOf({ archiveFiles, dllFiles }: Packed): WorkshopArchiveFileInfo[] {
  const all: WorkshopArchiveFileInfo[] = archiveFiles?.length ? archiveFiles : (dllFiles ?? []).map((file) => ({ ...file, isDll: true }));
  const rank = (file: WorkshopArchiveFileInfo) => (file.suspiciousPe ? 0 : file.isDll ? 1 : 2);
  return [...all].sort((a, b) => rank(a) - rank(b));
}

const coded = (one: Packed) => Boolean(one.containsCode || one.dllFiles?.length || one.archiveFiles?.some((file) => file.isDll || file.suspiciousPe));

/** 这件投稿里有没有代码。等着审核的新版本里有，也算有。 */
export const hasCode = (item: WorkshopModItem) => coded(item) || waitingOf(item).some(coded);
export const versionHasCode = coded;

/**
 * 处理完一件投稿，它变成什么样子。服务器答复了新的就用新的；答复里没有写到的，照做了什么来算。
 * 这一件留在原处，只换状态：不重新读清单，下面的就不会移上来，免得接着点到没有看过的那一件。
 */
export function settledItem(item: WorkshopModItem, action: Action, versionId: string | undefined, answer: { status?: string; deleted?: boolean; item?: WorkshopModItem }, note = ''): WorkshopModItem {
  if (action === 'delete' || answer.deleted) return { ...item, status: 'deleted' };
  const next: WorkshopModItem = { ...item, ...answer.item };
  if (versionId) {
    if (!answer.item?.versions) next.versions = item.versions?.map((version) => (version.id === versionId ? { ...version, reviewStatus: BECOMES[action], reviewNote: note || version.reviewNote } : version));
    if (answer.item?.pendingVersionCount === undefined) next.pendingVersionCount = waitingOf(next).length;
  } else if (!answer.item) {
    next.status = answer.status ?? BECOMES[action];
    if (note) next.reviewNote = note;
  }
  return next;
}

/** 审核中途换了文件，服务器靠这个认得出来：通过和恢复上架都带上看到的那一份的校验值。 */
export const seenHash = (action: Action, seen: { sha256?: string }) => (action === 'approve' || action === 'restore' ? seen.sha256 || undefined : undefined);

/** 怎么安装，照作者投稿时选的写。叫法和模组页的 formatName 一样，多一种插件。 */
export function installName(kind: string | undefined, zh: boolean): string {
  if (kind === 'plugin_mod') return zh ? '星枢插件（DLL）' : 'XingShu plugin (DLL)';
  return formatName(kind ?? '', zh) || (zh ? '模组包' : 'Mod package');
}

/** 一共几个版本，前两个叫什么。下架、删除会连它们一起。只有一个的不写。 */
export function versionsOf(item: Pick<WorkshopModItem, 'versionCount' | 'platformLabels'>, zh: boolean): string {
  const count = Number(item.versionCount ?? 0);
  if (!(count > 1)) return '';
  const names = (item.platformLabels ?? []).map((one) => String(one ?? '').replace(/\s*\/\s*iOS|iOS\s*\/\s*/giu, '').trim()).filter((one) => one && !/ios/iu.test(one)).slice(0, 2);
  if (zh) return `${count} 个版本${names.length ? `（${names.join('、')}${count > names.length ? '等' : ''}）` : ''}`;
  return `${count} versions${names.length ? ` (${names.join(', ')}${count > names.length ? '…' : ''})` : ''}`;
}

/** 清单里的这一件换成新的样子，别的不动。 */
export const swapped = <T extends { id: string }>(items: readonly T[], next: T): T[] => items.map((one) => (one.id === next.id ? next : one));

// -- 信誉 ---------------------------------------------------------------------------
/** 限制车队的那一项。勾选、标签、记录、提示里都用这一个说法。 */
export const banName = (zh: boolean) => (zh ? '限制进入高信誉车队' : 'Bar from trusted squads');
/** 分值怎么写。减号用和加号一样宽的那个。 */
export const signed = (n: number) => (n > 0 ? `+${n}` : n < 0 ? `−${Math.abs(n)}` : '0');

export function deltaSaid(n: number, zh: boolean): string {
  if (!n) return zh ? '不扣分' : 'no points off';
  return n < 0 ? (zh ? `扣 ${-n} 分` : `${-n} points off`) : zh ? `加 ${n} 分` : `${n} points added`;
}

/** 手动裁定能选的分值，和它一般用在什么时候。 */
export const RULINGS: ReadonlyArray<{ delta: number; zh: string; en: string }> = [
  { delta: -20, zh: '严重违规', en: 'Serious' },
  { delta: -10, zh: '中等违规', en: 'Moderate' },
  { delta: -5, zh: '轻度警示', en: 'Minor' },
  { delta: 0, zh: '只写标签或限制车队', en: 'Badge or limit only' },
  { delta: 5, zh: '申诉补偿', en: 'Appeal upheld' },
  { delta: 10, zh: '表现嘉奖', en: 'Commendation' },
];
export const PENALTIES: readonly number[] = [0, -5, -10, -20, -30];
export const USUAL = -10;

/** 游戏里的 UID：只有数字。前后多打的空格、# 不算。 */
export function uidOf(text: string): string {
  const uid = text.trim().replace(/^#/u, '');
  return /^\d{1,20}$/u.test(uid) ? uid : '';
}

/** 处理完一条反馈，它变成什么样子。答复里没有写全的，照做了什么来算。 */
export function settledReport(report: AdminCreditReportItem, answer: Partial<AdminCreditReportItem> | undefined, action: 'approve' | 'reject'): AdminCreditReportItem {
  const next = { ...report, ...answer };
  return { ...next, targetProfile: answer?.targetProfile ?? report.targetProfile, status: answer?.status && answer.status !== 'pending' ? answer.status : action === 'approve' ? 'approved' : 'rejected' };
}

// -- 重置密码 -------------------------------------------------------------------------
export const SHORTEST = 8;
export const LONGEST = 128;
export const NOTE = 160;

export function passwordTrouble(password: string, zh: boolean): string {
  if (!password.trim()) return zh ? '请填写新密码，不能只有空格。' : 'Enter a new password. Spaces alone will not do.';
  if (password.length < SHORTEST || password.length > LONGEST) return zh ? `新密码需要 ${SHORTEST} 到 ${LONGEST} 位。` : `Use ${SHORTEST} to ${LONGEST} characters.`;
  return '';
}

/** 认错的字母和数字（I l 1、O o 0）都不用，念给对方听、照着抄都不会错。 */
const UPPER = 'ABCDEFGHJKLMNPQRSTUVWXYZ';
const LOWER = 'abcdefghijkmnpqrstuvwxyz';
const DIGITS = '23456789';

/** 0 到 below 之间的一个整数，每个都一样容易出现。 */
function pickBelow(below: number): number {
  const most = Math.floor(2 ** 32 / below) * below;
  const box = new Uint32Array(1);
  do crypto.getRandomValues(box);
  while (box[0] >= most);
  return box[0] % below;
}

/** 随机的强密码：大写、小写、数字各至少两个，先后打乱。 */
export function strongPassword(length = 14): string {
  const all = UPPER + LOWER + DIGITS;
  const chars = [UPPER, UPPER, LOWER, LOWER, DIGITS, DIGITS].map((pool) => pool[pickBelow(pool.length)]);
  while (chars.length < length) chars.push(all[pickBelow(all.length)]);
  for (let i = chars.length - 1; i > 0; i -= 1) {
    const j = pickBelow(i + 1);
    [chars[i], chars[j]] = [chars[j], chars[i]];
  }
  return chars.join('');
}

const REPORTS: Readonly<Record<string, readonly [string, string]>> = { pending: ['待处理', 'Waiting'], approved: ['已采纳', 'Accepted'], rejected: ['已驳回', 'Rejected'] };

/** 一条反馈处理到哪一步。 */
export const reportState = (status: string, zh: boolean): string => REPORTS[status]?.[zh ? 0 : 1] ?? status;
