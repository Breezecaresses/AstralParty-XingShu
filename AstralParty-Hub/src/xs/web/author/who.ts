import type { PlatformUser, PublicAuthorProfile } from '../../../shared/platformAccountClient.ts';
import type { WorkshopModItem } from '../../../shared/workshopClient.ts';

/** 作者的主页上，这个人是谁、大标题和几个数字怎么写。 */

const OFFICIAL = 'xingshu.launcher.';

const same = (value: unknown, want: string) => value !== null && value !== undefined && String(value).trim().toLowerCase() === want;

/**
 * 工坊清单里已经有的、这位作者的模组：作者的资料还在路上时先摆出来。
 * key 是地址里写的：UID、用户名，没有账号的作者是名字，另外还有一个 official。
 */
export function worksOf(items: readonly WorkshopModItem[], key: string): WorkshopModItem[] {
  let want = key.trim().toLowerCase();
  if (!want) return [];
  if (want === 'official') {
    const first = items.find((item) => item.id.startsWith(OFFICIAL));
    if (!first?.authorKey) return items.filter((item) => item.id.startsWith(OFFICIAL));
    want = first.authorKey.toLowerCase();
  }
  return items.filter((item) => same(item.authorKey, want) || same(item.authorUid, want) || same(item.author, want));
}

/**
 * 从模组上认得出的名字。同一位作者的模组上写着不同的名字时（官方那位就是），要等资料来了才知道，先空着；
 * waiting 是还在等。等不来了，就用写得最多的那个。
 */
export function nameFrom(works: readonly WorkshopModItem[], waiting: boolean): string {
  const count = new Map<string, number>();
  for (const { author } of works) count.set(author.trim(), (count.get(author.trim()) ?? 0) + 1);
  const names = [...count].sort((a, b) => b[1] - a[1]).map(([name]) => name);
  return waiting && names.length > 1 ? '' : (names[0] ?? '');
}

/** 大标题的两行。名字还不知道时，第一行是空的，把位置留出来。 */
export function titleOf(name: string, count: number, zh: boolean): readonly [string, string] {
  if (zh) return [name && `${name}，`, count ? `做了 ${count} 个模组。` : '还没有发布过模组。'];
  return [name, count ? `made ${count} ${count === 1 ? 'mod' : 'mods'}.` : 'has not published a mod yet.'];
}

/** 加入的日子。一直写年份：账号可能是好几年前的。 */
export function joinedOf(seconds: number | null | undefined, zh: boolean): string {
  const at = new Date((seconds ?? 0) * 1000);
  if (!seconds || Number.isNaN(at.getTime())) return '';
  return zh ? `${at.getFullYear()} 年 ${at.getMonth() + 1} 月 ${at.getDate()} 日` : at.toLocaleDateString('en-US', { year: 'numeric', month: 'short', day: 'numeric' });
}

/** 头像下面的几个数字。没有的不写。waiting 是资料还在路上：有账号的先把加入时间的位置留出来，来了以后别的东西不会动。 */
export function factsOf(author: PublicAuthorProfile | null, works: readonly WorkshopModItem[], zh: boolean, waiting = false): ReadonlyArray<readonly [name: string, value: string]> {
  const sum = (of: (item: WorkshopModItem) => number | null | undefined) => works.reduce((total, item) => total + (of(item) ?? 0), 0);
  const downloads = author?.totalDownloads ?? sum((item) => item.downloads);
  const reactions = author?.totalReactions ?? sum((item) => item.reactionTotal);
  const uid = author ? author.uid : works[0]?.authorUid;
  const facts: Array<readonly [string, string]> = [
    [zh ? '累计下载' : 'Downloads', works.length ? (zh ? `${downloads.toLocaleString()} 次` : downloads.toLocaleString()) : ''],
    [zh ? '收到的表情' : 'Reactions', reactions ? (zh ? `${reactions.toLocaleString()} 个` : reactions.toLocaleString()) : ''],
    [zh ? '加入时间' : 'Joined', joinedOf(author?.createdAt, zh) || (waiting && !author && uid ? '\u00a0' : '')],
    ['UID', uid ? String(uid) : ''],
  ];
  return facts.filter(([, value]) => value);
}

/** 自己写的简介。没有关联账号的作者，服务器会填上一句“尚未关联……”，那不是他写的。 */
export const bioOf = (author: PublicAuthorProfile | null) => (author?.id ? (author.bio ?? '').trim() : '');

/** 看的是不是自己。 */
export function isMine(author: PublicAuthorProfile | null, user: Pick<PlatformUser, 'id' | 'role'> | null): boolean {
  if (!author || !user) return false;
  return author.id ? author.id === user.id : author.isOfficial && (user.role || '').toLowerCase() === 'official';
}
