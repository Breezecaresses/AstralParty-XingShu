import type { PlatformUser } from '../../../../shared/platformAccountClient.ts';
import type { WorkshopChangelogEntry, WorkshopModItem, WorkshopVersionEntry } from '../../../../shared/workshopClient.ts';
import { MAX_WORKSHOP_UPLOAD_BYTES, sanitizeWorkshopPlatforms } from '../../../../shared/workshopClient.ts';
import { MB, sizeTrouble, textTrouble, type Chosen } from '../../form/edits.ts';
import type { Came } from '../came.ts';
import { channelName, compareVersions, PC_CHANNELS } from '../packages.ts';
import { linkOf } from '../site.ts';
import { videoOf } from '../video.ts';

/** 作者管理自己的模组时要算的东西。只有计算，好写测试。 */

/* -- 谁能管理，管理完回哪里 -------------------------------------------------------------- */

type Owned = Pick<WorkshopModItem, 'viewerState' | 'ownerUserId'>;
type Person = Pick<PlatformUser, 'id'> | null | undefined;

export const isAuthor = (item: Owned, user: Person): boolean => Boolean(item.viewerState?.isOwner || (user && item.ownerUserId === user.id));

/** 能不能进管理页。管理员能替别人管理，不过不算作者。 */
export const canManage = (item: Owned, user: Person, admin: boolean): boolean => isAuthor(item, user) || Boolean(user && admin);

/** “谁能看到”里最窄的那一项。管理员也看得到，不能写“只有自己”；别处提到这一项时用同一个说法。 */
export const privateName = (own: boolean, zh: boolean): string => (zh ? `只有${own ? '自己' : '作者'}和管理员` : `Only ${own ? 'you' : 'the author'} and the admins`);

export const MINE = '/account?tab=projects';

/** 管理页左上角的“返回”去哪里：从“我的模组”来的回那里去，其余的回这个模组自己的介绍页。spot 是那一页在历史里的第几条。 */
export const homeOf = (came: Came, stay: Came, look: string): { to: string; state?: Came; spot?: number } =>
  came.mine === undefined ? { to: look, state: stay, spot: came.look } : { to: MINE, spot: came.mine };

/* -- 现状：最上面那句话 ---------------------------------------------------------------- */

type Stated = Pick<WorkshopModItem, 'status' | 'visibility' | 'versions' | 'pendingVersionCount' | 'reviewNote'>;

/** 有几个新版本等着审核。 */
export const waitingOf = (item: Stated): number =>
  (item.versions ?? []).filter((version) => version.reviewStatus === 'pending' && version.id).length || item.pendingVersionCount || 0;

/** title 是标题那句话，text 是下面补充的一句，可能是空的。说法和模组页上的审核提示一致。own：在看的是不是作者，管理员也看得到这些话。 */
export function stateOf(item: Stated, name: string, zh: boolean, own = true): { title: string; text: string } {
  const status = item.status || 'approved';
  // 名字以字母或数字结尾时，和后面的中文隔开。
  const who = zh && /[\w)]$/u.test(name) ? `${name} ` : name;
  if (status === 'pending') {
    return zh ? { title: `${who}正在等待审核。`, text: '通过以后，其他人才能看到和下载。' } : { title: `${who} is waiting for review.`, text: 'Others will see it once it is approved.' };
  }
  if (status === 'rejected') {
    const why = Boolean(item.reviewNote?.trim());
    return zh
      ? { title: `${who}没有通过审核。`, text: `${own ? '' : '作者'}${why ? '按审核说明改好以后' : '改好以后'}，上传新版本就会重新审核。` }
      : { title: `${who} was not approved.`, text: !own ? 'It will be reviewed again once the author uploads a new version.' : why ? 'Fix the points in the review note, then upload a new version.' : 'Upload a new version once it is fixed.' };
  }
  if (status === 'unpublished') {
    return zh
      ? { title: `${who}已经下架。`, text: `现在只有${own ? '你' : '作者'}和管理员看得到。` }
      : { title: `${who} has been taken down.`, text: `Only ${own ? 'you' : 'the author'} and the admins can see it.` };
  }
  // 服务器以后多出别的状态时，至少不说成已经上架。
  if (status !== 'approved') return zh ? { title: `${who}还没有上架。`, text: '' } : { title: `${who} is not live yet.`, text: '' };
  const waiting = waitingOf(item);
  const text = !waiting ? '' : zh ? '新版本通过以后才会出现在“下载文件”里，现在的版本照常可以下载。' : 'The current version stays available meanwhile.';
  if (zh) {
    const now = item.visibility === 'private' ? `${who}目前只有${own ? '你' : '作者'}和管理员能看到` : item.visibility === 'unlisted' ? `${who}已经上架，凭链接访问` : `${who}已经上架`;
    return { title: `${now}${waiting ? `，${waiting} 个新版本正在等待审核` : ''}。`, text };
  }
  const now = item.visibility === 'private' ? `Only ${own ? 'you' : 'the author'} and the admins can see ${who}` : item.visibility === 'unlisted' ? `${who} is live for anyone with the link` : `${who} is live`;
  return { title: `${now}${waiting ? `, and ${waiting} new version${waiting === 1 ? ' is' : 's are'} waiting for review` : ''}.`, text };
}

/* -- 版本 ---------------------------------------------------------------------------- */

type Versioned = Pick<WorkshopModItem, 'version' | 'versions' | 'platforms'> & Partial<Pick<WorkshopModItem, 'downloadUrl'>>;

/** 最后一个数字加一：1.6.1 → 1.6.2，3.3.0-r3 → 3.3.0-r4。结尾不是数字的猜不准，留空让作者自己写。 */
export function bump(version: string): string {
  const parts = version.trim().match(/^(.*?)(\d+)$/u);
  return parts ? parts[1] + String(Number(parts[2]) + 1).padStart(parts[2].length, '0') : '';
}

/** 传过的版本里最新的一个，等着审核的也算。 */
export const newestOf = (item: Versioned): string =>
  [item.version ?? '', ...(item.versions ?? []).map((entry) => entry.version)]
    .map((version) => version.trim())
    .reduce((best, version) => (version && (!best || compareVersions(version, best) > 0) ? version : best), '');

/** 上传新版本时先填好的版本号。一个文件都没有传过的，现在的版本号还没有用掉，就用它。 */
export function nextVersion(item: Versioned): string {
  const used = Boolean(item.versions?.length || item.downloadUrl);
  return used ? bump(newestOf(item)) : (item.version ?? '').trim();
}

/** 版本号会写进启动器的安装链接，只能用链接里认得的字符（和 shared/launcherDeepLink.ts 一致）。 */
export function versionTrouble(text: string, zh: boolean): string {
  const version = text.trim();
  if (!version) return zh ? '版本号不能留空。' : 'The version cannot be empty.';
  if (/^[\w.+-]{1,64}$/u.test(version) && !version.includes('..')) return '';
  return zh ? '版本号只能使用数字、字母、点、加号、连字符和下划线。' : 'Use digits, letters, dots, plus signs, hyphens and underscores only.';
}

/** 等着审核的放在最前面，其余照服务器的顺序。 */
export const versionRows = (item: Pick<WorkshopModItem, 'versions'>): WorkshopVersionEntry[] => {
  const all = item.versions ?? [];
  const waiting = (entry: WorkshopVersionEntry) => entry.reviewStatus === 'pending';
  return [...all.filter(waiting), ...all.filter((entry) => !waiting(entry))];
};

/* -- 适用平台 -------------------------------------------------------------------------- */

const PHONE = ['ANDROID_CN', 'PE', 'MOBILE'];

/** 上传时能选的四种。value 和 shared/workshopClient.ts 里的一样，直接发给服务器。 */
export const PRESETS: ReadonlyArray<{ value: string; zh: string; en: string }> = [
  { value: 'STEAM_CN,TAPTAP,BILIBILI,WEGAME', zh: '电脑（Steam 国服、TapTap、B 站、WeGame）', en: 'PC (Steam CN, TapTap, Bilibili, WeGame)' },
  { value: 'STEAM_CN,TAPTAP,BILIBILI,WEGAME,ANDROID_CN', zh: '电脑和安卓手机通用', en: 'PC and Android' },
  { value: 'PE,ANDROID_CN', zh: '仅安卓手机', en: 'Android only' },
  { value: 'STEAM_CN', zh: '仅 Steam 国服', en: 'Steam CN only' },
];

const setOf = (platforms: readonly string[]) =>
  [...new Set(sanitizeWorkshopPlatforms(platforms).map((code) => (PHONE.includes(code) ? 'ANDROID_CN' : code)))].sort().join();

/** 这些平台正好是四种里的哪一种。对不上时是空的。 */
export const presetOf = (platforms: readonly string[]): string => PRESETS.find((preset) => setOf(preset.value.split(',')) === setOf(platforms))?.value ?? '';

/** 上传时先选好哪一种：以前的文件全都一样才替作者选，电脑和手机分开传的要自己选，免得选错了没发现。 */
export function presetFor(item: Versioned): string {
  const seen = new Set((item.versions?.length ? item.versions.map((entry) => entry.platforms ?? []) : [item.platforms ?? []]).map(presetOf));
  return seen.size === 1 ? [...seen][0] : '';
}

/**
 * 勾选或取消一个平台。安卓有几种写法，取消时一起去掉；清单里没有的写法原样留着。
 * base 是服务器上的：重新勾选时照它原来的写法和顺序放回去，取消又勾上就不算改动。
 */
export function togglePlatform(platforms: readonly string[], code: string, base: readonly string[] = []): string[] {
  const mine = (one: string) => (code === 'ANDROID_CN' ? PHONE.includes(one) : one === code);
  const back = base.filter(mine);
  const next = platforms.some(mine) ? platforms.filter((one) => !mine(one)) : [...platforms, ...(back.length ? back : [code])];
  return [...base.filter((one) => next.includes(one)), ...next.filter((one) => !base.includes(one))];
}

export const hasPlatform = (platforms: readonly string[], code: string): boolean => platforms.some((one) => (code === 'ANDROID_CN' ? PHONE.includes(one) : one === code));

/** 给人看的说法：电脑和安卓手机、Steam、TapTap。 */
export function platformWords(platforms: readonly string[], zh: boolean): string {
  const codes = sanitizeWorkshopPlatforms(platforms);
  const pc = codes.filter((code) => !PHONE.includes(code));
  const every = pc.includes('PC') || PC_CHANNELS.every((code) => pc.includes(code));
  const words = every ? (zh ? '电脑' : 'PC') : pc.map((code) => channelName(code, zh)).join(zh ? '、' : ', ');
  return [words, codes.length > pc.length && (zh ? '安卓手机' : 'Android')].filter(Boolean).join(zh ? '和' : ' and ');
}

/* -- 文件：先在本机查，不合适的不用等上传完才知道 -------------------------------------------- */

export const COVER_LIMIT = 2 * MB;
export const SHOT_LIMIT = 4 * MB;
export const MOST_SHOTS = 12;

/** 模组文件能不能传。能传时是空的，否则是给人看的一句话。 */
export function archiveTrouble(file: Chosen, zh: boolean): string {
  if (!/\.(?:zip|xspkg|apmm)$/iu.test(file.name)) return zh ? '只能上传 .zip、.xspkg 或 .apmm 文件。' : 'Only .zip, .xspkg and .apmm files can be uploaded.';
  return sizeTrouble(file.size, MAX_WORKSHOP_UPLOAD_BYTES, zh);
}

/* -- 网址 ---------------------------------------------------------------------------- */

export const tidySlug = (text: string): string => text.trim().toLowerCase();

/** 网址名。规则和新建模组时一样：2 到 49 个小写字母、数字、连字符和下划线，开头是字母或数字。 */
export function slugTrouble(text: string, zh: boolean): string {
  const slug = tidySlug(text);
  if (!slug) return zh ? '网址名不能留空。' : 'The address cannot be empty.';
  if (!/^[a-z0-9_-]+$/u.test(slug)) return zh ? '网址名只能使用字母、数字、连字符和下划线。' : 'Use letters, digits, hyphens and underscores only.';
  if (!/^[a-z0-9]/u.test(slug)) return zh ? '网址名需要以字母或数字开头。' : 'Start with a letter or a digit.';
  if (slug.length < 2 || slug.length > 49) return zh ? '网址名需要 2 到 49 个字符。' : 'Use 2 to 49 characters.';
  return '';
}

/** 外部链接：可以不填，填了就要是完整的 https 网址。像 https://github.com:user/repo 这样写坏了的，开头对也不行。 */
export function linkTrouble(text: string, zh: boolean): string {
  const link = text.trim();
  if (!link) return '';
  if (!/^https:\/\/[^/\s]+\.\S+$/iu.test(link) || !linkOf(link)) return zh ? '请填写以 https:// 开头的完整网址。' : 'Enter a full address starting with https://.';
  return textTrouble(link, { most: 500 }, zh);
}

/** 从 B 站等应用里复制出来的多半是“【标题】 网址”，只取网址。 */
export const tidyVideo = (text: string): string => text.match(/https?:\/\/[^\s"'<>，。】]+/iu)?.[0] ?? text.trim();

export function videoTrouble(text: string, zh: boolean): string {
  const link = tidyVideo(text);
  if (!link) return '';
  if (!videoOf(link)) return zh ? '请填写完整的视频网址。' : 'Enter the full address of the video.';
  return textTrouble(link, { most: 300 }, zh);
}

/* -- 标签 ---------------------------------------------------------------------------- */

const MOST_TAGS = 8;

/** “.xspkg”这种是服务器加的文件格式，不给作者看，保存时原样带回去。 */
const internal = (tag: string) => tag.startsWith('.');

export const tagsText = (tags: readonly string[], zh: boolean): string => tags.filter((tag) => !internal(tag)).join(zh ? '，' : ', ');

/** 作者写的标签：用逗号、顿号、分号或换行隔开，去掉空的、重复的和开头的 #。 */
export function tidyTags(text: string): string[] {
  const tags: string[] = [];
  for (const raw of text.split(/[,，、;；\n]+/u)) {
    const tag = raw.replace(/^[\s#＃]+/u, '').replace(/\s+/gu, ' ').trim();
    if (tag && !tags.some((one) => one.toLowerCase() === tag.toLowerCase())) tags.push(tag);
  }
  return tags;
}

export const tagsToSave = (text: string, now: readonly string[]): string[] => [...tidyTags(text), ...now.filter(internal)];

/** 作者最多能写几个。服务器加的那几个也占名额。 */
export const mostTags = (now: readonly string[]): number => MOST_TAGS - now.filter(internal).length;

export function tagsTrouble(text: string, now: readonly string[], zh: boolean): string {
  const most = mostTags(now);
  const count = tidyTags(text).length;
  return count > most ? (zh ? `最多 ${most} 个标签，现在有 ${count} 个。` : `At most ${most} tags; there are ${count}.`) : '';
}

/* -- 许可证 --------------------------------------------------------------------------- */

const squash = (text: string) => text.toLowerCase().replace(/[^\p{L}\p{N}]+/gu, '');

/** 现在的许可证是清单里的哪一项，写法稍有不同也算。清单里没有的是作者自己填写的，返回空的。 */
export const licenseIn = (license: string, presets: readonly string[]): string => presets.find((one) => squash(one) === squash(license)) ?? '';

/* -- 更新记录：每次保存都是整份覆盖，所以按内容认条目，不按第几条 -------------------------------- */

export const MOST_UPDATES = 30;

export const sameUpdate = (a: WorkshopChangelogEntry, b: WorkshopChangelogEntry): boolean =>
  a.version === b.version && a.date === b.date && a.title === b.title && a.notes === b.notes;

/** 列表里用的键。记录没有编号，用内容当键；内容一样的两条也分得开。 */
export const updateKeys = (list: readonly WorkshopChangelogEntry[]): string[] =>
  list.map((entry, i) => `${list.slice(0, i).filter((one) => sameUpdate(one, entry)).length}|${JSON.stringify([entry.version, entry.date, entry.title, entry.notes])}`);

export interface UpdateRow {
  key: string;
  entry: WorkshopChangelogEntry;
  /** 正在修改。 */
  open: boolean;
  /** 清单里已经没有这一条了：在别处改过，或者删掉了。 */
  gone: boolean;
}

/**
 * 更新记录画成哪几行。editing 是正在修改的几条，at 是点“修改”时排在第几。
 * 正在修改、清单里却已经没有了的，在原来的位置上接着画，写到一半的内容不能丢。
 */
export function updateRows(list: readonly WorkshopChangelogEntry[], editing: ReadonlyMap<string, { entry: WorkshopChangelogEntry; at: number }>): UpdateRow[] {
  const rows: UpdateRow[] = updateKeys(list).map((key, i) => ({ key, entry: list[i], open: editing.has(key), gone: false }));
  for (const [key, { entry, at }] of editing) {
    if (!rows.some((row) => row.key === key)) rows.splice(at, 0, { key, entry, open: true, gone: true });
  }
  return rows;
}

/** 新的放在最前面。满了以后最早的会被去掉，dropped 是去掉的那几条，要先告诉作者。 */
export function addUpdate(list: readonly WorkshopChangelogEntry[], entry: WorkshopChangelogEntry): { list: WorkshopChangelogEntry[]; dropped: WorkshopChangelogEntry[] } {
  const all = [entry, ...list];
  return { list: all.slice(0, MOST_UPDATES), dropped: all.slice(MOST_UPDATES) };
}

/** 改其中一条。这一条已经不在了，或者在别处改过，返回 null，不能硬盖上去。 */
export function replaceUpdate(list: readonly WorkshopChangelogEntry[], old: WorkshopChangelogEntry, next: WorkshopChangelogEntry): WorkshopChangelogEntry[] | null {
  const at = list.findIndex((one) => sameUpdate(one, old));
  return at < 0 ? null : list.map((one, i) => (i === at ? next : one));
}

/** 删除其中一条。内容完全相同的有两条时，只删一条。 */
export function removeUpdate(list: readonly WorkshopChangelogEntry[], old: WorkshopChangelogEntry): WorkshopChangelogEntry[] | null {
  const at = list.findIndex((one) => sameUpdate(one, old));
  return at < 0 ? null : list.filter((_, i) => i !== at);
}

/** 新增记录时先填好的版本号：最新的那个版本还没有写过记录，就是它。 */
export function versionToTell(item: Versioned & Pick<WorkshopModItem, 'changelog'>): string {
  const newest = newestOf(item);
  return newest && !(item.changelog ?? []).some((entry) => compareVersions(entry.version, newest) === 0) ? newest : '';
}

/** 记录上的日期，按作者自己所在的时区。用 toISOString 的话，国内早上八点以前会写成前一天。 */
export function dateOf(at: Date): string {
  const two = (value: number) => String(value).padStart(2, '0');
  return `${at.getFullYear()}-${two(at.getMonth() + 1)}-${two(at.getDate())}`;
}

/* -- 离开这一页 -------------------------------------------------------------------------- */

/** 离开以前问的话。busy 是正在提交的几节，drafts 是写了没保存的几节，都写它们的名字。 */
export function leaveWords(busy: readonly string[], drafts: readonly string[], zh: boolean): { title: string; lead: string; stay: string; go: string } {
  const list = (names: readonly string[]) => (zh ? names.map((name) => `“${name}”`).join('') : names.join(', '));
  const lost = !drafts.length ? '' : zh ? `离开以后，${list(drafts)}里没有保存的内容会丢失。` : `If you leave, unsaved content will be lost: ${list(drafts)}.`;
  if (!busy.length) {
    return zh ? { title: '还有内容没有保存。', lead: lost, stay: '继续编辑', go: '不保存，离开' } : { title: 'Some changes are not saved.', lead: lost, stay: 'Keep editing', go: 'Leave without saving' };
  }
  return zh
    ? { title: '还有内容没有提交完。', lead: `${list(busy)}正在提交。离开以后仍会继续，没有成功时不会另外提醒，请过一会儿回到这一页核对。${lost}`, stay: '留在这一页', go: '离开' }
    : { title: 'Something is still being sent.', lead: `This goes on after you leave: ${list(busy)}. You will not be told if it fails, so check this page again later. ${lost}`.trim(), stay: 'Stay here', go: 'Leave' };
}

/** 还是在这一屏：只是换了网址名，或者地址后面多了点东西。names 是这个模组的编号和用过的网址名。 */
export function stays(to: { pathname: string; search: string }, names: ReadonlySet<string>): boolean {
  const name = to.pathname.match(/^\/mod\/([^/]+)\/?$/u)?.[1];
  if (!name || new URLSearchParams(to.search).get('tab') !== 'settings') return false;
  try {
    return names.has(decodeURIComponent(name));
  } catch {
    return false;
  }
}
