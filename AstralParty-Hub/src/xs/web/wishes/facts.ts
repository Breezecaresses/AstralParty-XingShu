import type {
  ModWishCategory,
  ModWishPlatform,
  ModWishSort,
  ModWishStatus,
  PluginFeedbackKind,
  PluginFeedbackPlatform,
  PluginFeedbackStatus,
} from '../../../shared/platformAccountClient';

export const WISH_CATEGORIES: readonly ModWishCategory[] = ['tool', 'skin', 'card', 'voice'];
export const WISH_PLATFORMS: readonly ModWishPlatform[] = ['both', 'pc', 'android'];
export const WISH_STATUSES: readonly ModWishStatus[] = ['open', 'planned', 'building', 'shipped', 'declined'];
export const WISH_SORTS: readonly ModWishSort[] = ['hot', 'latest', 'shipped'];

export const FB_KINDS: readonly PluginFeedbackKind[] = ['bug', 'crash', 'compat', 'ux', 'other'];
export const FB_PLATFORMS: readonly PluginFeedbackPlatform[] = ['pc', 'android', 'web', 'both'];
export const FB_STATUSES: readonly PluginFeedbackStatus[] = ['open', 'investigating', 'resolved', 'closed'];

export const SYSTEM_TARGETS = [
  { id: 'system.launcher', zh: '星枢启动器 (PC / 安卓)', en: 'XingShu Launcher (PC / Android)' },
  { id: 'system.runtime', zh: '星枢运行时核心框架', en: 'XingShu Runtime Core' },
  { id: 'system.workshop', zh: '星枢网页工坊', en: 'XingShu Web Workshop' },
] as const;

export const LIMITS = {
  title: { least: 3, most: 80 },
  detail: { least: 6, most: 1500 },
  ref: { most: 120 },
  version: { most: 48 },
  contact: { most: 64 },
  name: { most: 24 },
} as const;

export function wishCategoryName(cat: ModWishCategory, zh: boolean): string {
  const map: Record<ModWishCategory, [string, string]> = {
    tool: ['功能', 'Feature'],
    skin: ['皮肤', 'Skin'],
    card: ['卡牌', 'Card'],
    voice: ['声音', 'Audio'],
  };
  return map[cat][zh ? 0 : 1];
}

export function wishPlatformName(plat: ModWishPlatform, zh: boolean): string {
  const map: Record<ModWishPlatform, [string, string]> = {
    both: ['PC / 安卓双端', 'PC & Android'],
    pc: ['仅 PC 端', 'PC only'],
    android: ['仅安卓 PE', 'Android PE'],
  };
  return map[plat][zh ? 0 : 1];
}

export function wishStatusName(status: ModWishStatus, zh: boolean): string {
  const map: Record<ModWishStatus, [string, string]> = {
    open: ['收集许愿', 'Open'],
    planned: ['已立项', 'Planned'],
    building: ['制作中', 'In progress'],
    shipped: ['已实装', 'Shipped'],
    declined: ['暂不考虑', 'Not planned'],
  };
  return map[status][zh ? 0 : 1];
}

export function wishSortName(sort: ModWishSort, zh: boolean): string {
  const map: Record<ModWishSort, [string, string]> = {
    hot: ['最想要优先', 'Most wanted'],
    latest: ['最新许愿', 'Newest'],
    shipped: ['已实装优先', 'Shipped first'],
  };
  return map[sort][zh ? 0 : 1];
}

export function fbKindName(kind: PluginFeedbackKind, zh: boolean): string {
  const map: Record<PluginFeedbackKind, [string, string]> = {
    bug: ['功能异常', 'Bug'],
    crash: ['闪退报错', 'Crash'],
    compat: ['渠道兼容', 'Compatibility'],
    ux: ['体验优化', 'UX Polish'],
    other: ['其他', 'Other'],
  };
  return map[kind][zh ? 0 : 1];
}

export function fbPlatformName(plat: PluginFeedbackPlatform, zh: boolean): string {
  const map: Record<PluginFeedbackPlatform, [string, string]> = {
    pc: ['PC 桌面端', 'Windows PC'],
    android: ['安卓 PE', 'Android PE'],
    web: ['网页工坊', 'Web Workshop'],
    both: ['双端通用', 'PC & Android'],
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

export function wishLeadOf(counts: Record<string, number> | undefined, zh: boolean): string {
  const all = counts?.all ?? 0;
  const active = (counts?.planned ?? 0) + (counts?.building ?? 0);
  const shipped = counts?.shipped ?? 0;
  if (!all) {
    return zh
      ? '告诉大家你最期待实装什么模组：点一下“我也想要”，呼声越高的越先考虑。'
      : 'Tell everyone which mod you want most. Vote on ideas to help prioritize what gets built next.';
  }
  if (zh) {
    const parts = [`共收到 ${all} 个玩家心愿`];
    if (active > 0) parts.push(`${active} 个已立项或在做`);
    if (shipped > 0) parts.push(`${shipped} 个已实装上线`);
    return `${parts.join('，')}。点一下“我也想要”，帮喜欢的点子冲榜。`;
  }
  return `${all} community wishes so far${shipped ? `, ${shipped} shipped` : ''}. Vote to bump the mods you want most.`;
}

export function fbLeadOf(counts: Record<string, number> | undefined, zh: boolean): string {
  const all = counts?.all ?? 0;
  const open = (counts?.open ?? 0) + (counts?.investigating ?? 0);
  const resolved = counts?.resolved ?? 0;
  if (!all) {
    return zh
      ? '官方模块、社区模组、双端启动器或工坊网页遇到故障都可以集中写在这里，方便追踪修复。'
      : 'Report bugs, crashes, or compatibility issues for any plugin, launcher, or workshop page in one place.';
  }
  if (zh) {
    const parts = [`共收到 ${all} 条插件与端侧反馈`];
    if (open > 0) parts.push(`${open} 条跟进中`);
    if (resolved > 0) parts.push(`${resolved} 条已修复`);
    return `${parts.join('，')}。遇到同样的问题点一下“我也是”，优先排查。`;
  }
  return `${all} plugin reports (${open} active, ${resolved} fixed). Click “Me too” if you hit the same issue.`;
}

export interface WishDraft {
  category: ModWishCategory;
  platform: ModWishPlatform;
  title: string;
  detail: string;
  referenceNote: string;
}

export const EMPTY_WISH: WishDraft = {
  category: 'tool',
  platform: 'both',
  title: '',
  detail: '',
  referenceNote: '',
};

export function wishTroublesOf(draft: WishDraft, zh: boolean): Partial<Record<keyof WishDraft, string>> {
  const out: Partial<Record<keyof WishDraft, string>> = {};
  const t = draft.title.trim();
  const d = draft.detail.trim();
  const r = draft.referenceNote.trim();
  if (t.length < LIMITS.title.least) out.title = zh ? `至少写 ${LIMITS.title.least} 个字。` : `Write at least ${LIMITS.title.least} characters.`;
  else if (t.length > LIMITS.title.most) out.title = zh ? `最多 ${LIMITS.title.most} 个字。` : `At most ${LIMITS.title.most} characters.`;
  if (d.length < LIMITS.detail.least) out.detail = zh ? `至少写 ${LIMITS.detail.least} 个字说明想要的效果。` : `Describe what you want in at least ${LIMITS.detail.least} characters.`;
  else if (d.length > LIMITS.detail.most) out.detail = zh ? `最多 ${LIMITS.detail.most} 个字。` : `At most ${LIMITS.detail.most} characters.`;
  if (r.length > LIMITS.ref.most) out.referenceNote = zh ? `最多 ${LIMITS.ref.most} 个字。` : `At most ${LIMITS.ref.most} characters.`;
  return out;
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
  if (d.length < LIMITS.detail.least) out.detail = zh ? `至少写 ${LIMITS.detail.least} 个字说明复现经过。` : `Describe the issue in at least ${LIMITS.detail.least} characters.`;
  else if (d.length > LIMITS.detail.most) out.detail = zh ? `最多 ${LIMITS.detail.most} 个字。` : `At most ${LIMITS.detail.most} characters.`;
  if (draft.appVersion.trim().length > LIMITS.version.most) out.appVersion = zh ? `最多 ${LIMITS.version.most} 个字。` : `At most ${LIMITS.version.most} characters.`;
  if (draft.contact.trim().length > LIMITS.contact.most) out.contact = zh ? `最多 ${LIMITS.contact.most} 个字。` : `At most ${LIMITS.contact.most} characters.`;
  return out;
}

export const pagesOf = (total: number, pageSize: number) => Math.max(1, Math.ceil(total / Math.max(1, pageSize)));
