import type { PlatformUser } from '../../../shared/platformAccountClient.ts';
import type { WorkshopModItem } from '../../../shared/workshopClient.ts';
import { textTrouble } from '../form/edits.ts';
import { waitingOf } from '../mod/manage/rules.ts';

/** 账号页里要算的东西。只有计算，好写测试。 */

/* -- 我的模组 -------------------------------------------------------------------------- */

const known = (text?: string | null) => (text ?? '').trim().toLowerCase();

/** 是不是自己发布的。管理员从服务器拿到的那一份里，还有官方内置的和别人发布的。 */
export function isOwn(item: Pick<WorkshopModItem, 'isSeed' | 'isOfficialSeed' | 'ownerUserId' | 'ownerUsername'>, user: Pick<PlatformUser, 'id' | 'username'>): boolean {
  if (item.isSeed || item.isOfficialSeed) return false;
  if (item.ownerUserId) return item.ownerUserId === user.id;
  return !item.ownerUsername || known(item.ownerUsername) === known(user.username);
}

type Stated = Pick<WorkshopModItem, 'status' | 'visibility' | 'versions' | 'pendingVersionCount' | 'reviewNote'>;

/** 还没有上架、没有通过、被下架的：排在最前面。 */
export const needsLook = (item: Pick<WorkshopModItem, 'status'>): boolean => Boolean(item.status) && item.status !== 'approved';

type Listed = { item: Parameters<typeof isOwn>[0] & Pick<WorkshopModItem, 'status'> };

/** “我的模组”分成几份：自己的，没有上架的和已经上架的；管理员还能管理的别人的，也把没有上架的排在前面。 */
export function partsOf<T extends Listed>(mods: readonly T[], user: Pick<PlatformUser, 'id' | 'username'>): { off: T[]; rest: T[]; others: T[] } {
  const own = mods.filter(({ item }) => isOwn(item, user));
  const others = mods.filter(({ item }) => !isOwn(item, user));
  const off = (some: readonly T[]) => some.filter(({ item }) => needsLook(item));
  const rest = (some: readonly T[]) => some.filter(({ item }) => !needsLook(item));
  return { off: off(own), rest: rest(own), others: [...off(others), ...rest(others)] };
}

/** 写在一行末尾的几个字。已经上架、人人都能看到的没有要说的。mild 是只说明一下。own：是不是自己的，管理员的清单里还有别人的。 */
export function markOf(item: Stated, zh: boolean, own = true): { text: string; mild?: boolean } | null {
  if (item.status === 'pending') return { text: zh ? '待审核' : 'In review' };
  if (item.status === 'rejected') return { text: zh ? '未通过' : 'Not approved' };
  if (item.status === 'unpublished') return { text: zh ? '已下架' : 'Taken down' };
  if (item.status && item.status !== 'approved') return { text: zh ? '草稿' : 'Draft', mild: true };
  if (waitingOf(item)) return { text: zh ? '新版本待审核' : 'Update in review' };
  if (item.visibility === 'private') return { text: own ? (zh ? '仅自己可见' : 'Only you') : zh ? '仅作者可见' : 'Author only', mild: true };
  if (item.visibility === 'unlisted') return { text: zh ? '仅链接可见' : 'Link only', mild: true };
  return null;
}

/* -- 游戏账号 -------------------------------------------------------------------------- */

export function uidTrouble(text: string, zh: boolean): string {
  const uid = text.trim();
  if (!uid) return zh ? '请填写游戏内的 UID。' : 'Enter the in-game UID.';
  // 公开查询最长收 18 位。
  return /^\d{4,18}$/u.test(uid) ? '' : zh ? 'UID 是 4 到 18 位数字。' : 'A UID is 4 to 18 digits.';
}

/** 还剩多久：1:05。 */
export const clock = (seconds: number): string => `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;

/* -- 资料 ------------------------------------------------------------------------------ */

export interface ProfileForm {
  displayName: string;
  email: string;
  bio: string;
}

export const NAME_LIMIT = 32;
export const BIO_LIMIT = 300;

export function profileTroubles(now: ProfileForm, zh: boolean): Partial<Record<keyof ProfileForm, string>> {
  const email = now.email.trim();
  return {
    displayName: textTrouble(now.displayName, { least: 1, most: NAME_LIMIT }, zh),
    email: !email || /^[^\s@]+@[^\s@]+\.[^\s@]+$/u.test(email) ? '' : zh ? '邮箱的写法不对，例如 name@example.com。' : 'This is not an email address. For example: name@example.com.',
    bio: textTrouble(now.bio, { most: BIO_LIMIT }, zh),
  };
}

/* -- 设置 ------------------------------------------------------------------------------ */

export const PASSWORD = { least: 8, most: 128 };

/** 密码前后的空格也算，不去掉。 */
export function passwordTroubles(old: string, next: string, zh: boolean): { old: string; next: string } {
  const length = [...next].length;
  return {
    old: old ? '' : zh ? '请填写当前密码。' : 'Enter your current password.',
    next: length < PASSWORD.least
      ? zh ? `新密码至少 ${PASSWORD.least} 位。` : `At least ${PASSWORD.least} characters.`
      : length > PASSWORD.most ? (zh ? `新密码最多 ${PASSWORD.most} 位。` : `At most ${PASSWORD.most} characters.`) : '',
  };
}
