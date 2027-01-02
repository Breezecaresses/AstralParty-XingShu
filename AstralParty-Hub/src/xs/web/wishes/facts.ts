import type {
  ModWishCategory,
  ModWishPlatform,
  ModWishSort,
  ModWishStatus,
} from '../../../shared/platformAccountClient';

export const WISH_CATEGORIES: readonly ModWishCategory[] = ['tool', 'skin', 'card', 'voice'];
export const WISH_PLATFORMS: readonly ModWishPlatform[] = ['both', 'pc', 'android'];
export const WISH_STATUSES: readonly ModWishStatus[] = ['open', 'planned', 'building', 'shipped', 'declined'];
export const WISH_SORTS: readonly ModWishSort[] = ['hot', 'latest', 'shipped'];

export type WishesTab = 'wishes' | 'feedback' | 'bot-feedback';

export function wishesTabOf(pathname: string, params: URLSearchParams): WishesTab {
  const tab = (params.get('tab') ?? '').trim().toLowerCase();
  if (pathname === '/bot-feedback' || tab === 'bot-feedback') return 'bot-feedback';
  if (pathname === '/feedback' || tab === 'feedback') return 'feedback';
  return 'wishes';
}

export const LIMITS = {
  title: { least: 3, most: 80 },
  detail: { least: 6, most: 1500 },
  ref: { most: 120 },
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
