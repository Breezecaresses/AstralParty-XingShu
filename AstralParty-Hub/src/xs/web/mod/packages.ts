import type { WorkshopModItem, WorkshopVersionEntry } from '../../../shared/workshopClient.ts';
import { sanitizeWorkshopPlatforms } from '../../../shared/workshopClient.ts';
import { linkOf } from './site.ts';

/**
 * 一个模组有哪些文件可以下载，怎么摆给玩家看。只有计算，好写测试。
 *
 * 作者把每个渠道、每种内容各传一份，最多的有十几个文件，标题是“原皮 · TapTap PC 全量版（11 Bundle）”这样。
 * 这里归成几行：内容相同、只是渠道不同的放在同一行，一个渠道一个按钮；同一样东西的旧版本收到最后。
 * 认不出来的标题照原样单独成一行，不会丢，也不会张冠李戴。
 */

/** 给谁用：电脑、安卓手机，或者同一个文件两边都能用。 */
export type Device = 'pc' | 'phone' | 'both';

export interface PackFile {
  /** 适配的电脑渠道。只给手机的文件是空的。 */
  channels: readonly string[];
  entry: WorkshopVersionEntry;
}

export interface Pack {
  /** 列表里用的键。 */
  id: string;
  /** 通用的文件，电脑上已经有更新的可以用、只剩手机还要用它时，就只算手机的。反过来也一样。 */
  device: Device;
  kind: 'release' | 'beta' | 'optional';
  /** 里面是什么：“原皮，全量版”。作者的标题里只有渠道和版本号时是空的。 */
  name: string;
  /** 作者写在括号里的补充。 */
  note: string;
  version: string;
  date: string;
  files: readonly PackFile[];
}

const PC = ['STEAM_CN', 'STEAM_GLOBAL', 'TAPTAP', 'BILIBILI', 'WEGAME'];
/** 国服的四个电脑渠道。四个都适配就不用一个个写。 */
export const PC_CHANNELS: readonly string[] = ['STEAM_CN', 'TAPTAP', 'BILIBILI', 'WEGAME'];
const PHONE = ['ANDROID_CN', 'PE', 'MOBILE'];
/** 安卓的几种写法，在这里算成同一个渠道。 */
const ANDROID = 'ANDROID';

export { channelName } from '../mods/platforms.ts';

/** 标题里说渠道、平台和版本号的字，旁边都另有地方写。 */
const PLACES = /steam\s*(?:国际服|国服)|steam|taptap|哔哩哔哩|bilibili|b\s*站|wegame|全\s*[4四]?\s*个?\s*(?:pc\s*)?渠道|[4四]\s*个?\s*(?:pc\s*)?渠道|(?:手机|安卓|电脑)(?:端|版)?|android|\bpc\b\s*端?|\bpe\b|通用|国服/giu;
const NUMBERS = /\bv?\d+(?:\.\d+)+(?:-?r\d+)?|\bv\d+\b/giu;
/** 去掉上面那些以后空了的括号。 */
const HOLLOW = /[（(【[［〔「『《]\s*[）)】\]］〕」』》]/gu;
/** 只剩下这些的，等于没有说里面是什么。 */
const NOTHING = /^(?:适配版?|专用|版本?|端|和|及|与|或|and|or|[\p{P}\p{S}\s])*$/iu;

const trim = (text: string) => text.replace(/\s+/gu, ' ').replace(/^[\s/、，,：:+—–-]+|[\s/、，,：:+—–-]+$/gu, '');
const squash = (text: string) => text.toLowerCase().replace(/[^\p{L}\p{N}]+/gu, '');

interface Named {
  /** 用来认“是不是同一样东西”。 */
  whole: string;
  /** 显示用，和模组名重复的那一段不写。 */
  short: string;
  note: string;
}

export function nameOf(title: string, modName: string): Named {
  const notes: string[] = [];
  const bare = title.replace(/[（(]([^（）()]*)[）)]/gu, (_, note: string) => {
    notes.push(note.replace(/\s+/gu, ' ').trim());
    return ' ';
  });
  const parts = bare.split(/\s*[·|｜]\s*/u).map((part) => trim(part.replace(PLACES, ' ').replace(NUMBERS, ' ').replace(HOLLOW, ' '))).filter((part) => !NOTHING.test(part));
  const known = squash(modName);
  const fresh = parts.filter((part) => [...part].length < 4 || !known.includes(squash(part)));
  // 只写着文件大小的括号，旁边已经有了。
  return { whole: parts.join('，'), short: fresh.join('，'), note: notes.filter((note) => note && !/^约?\s*[\d.]+\s*[kmg]b$/iu.test(note)).join('，') };
}

/** 比较版本号：1.6.1 比 1.5 新，3.3.0-r3 比 3.3.0-r2 新，1.0.0-beta 比 1.0.0 旧。 */
export function compareVersions(a: string, b: string): number {
  const early = (text: string) => (/alpha|beta|rc|pre|测试/iu.test(text) ? 1 : 0);
  const left = (a.match(/\d+/gu) ?? []).map(Number);
  const right = (b.match(/\d+/gu) ?? []).map(Number);
  if (early(a) !== early(b) && left.slice(0, 3).join() === right.slice(0, 3).join()) return early(b) - early(a);
  for (let i = 0; i < Math.max(left.length, right.length); i += 1) {
    const by = (left[i] ?? 0) - (right[i] ?? 0);
    if (by) return by;
  }
  return 0;
}

/** 这个文件给哪几个渠道用，安卓也算一个。只写着“电脑”的、什么都没有写的，按国服四个电脑渠道都能用算。 */
function placesFor(platforms: readonly string[]): string[] {
  const phone = platforms.some((code) => PHONE.includes(code));
  const pc = platforms.filter((code) => PC.includes(code));
  const every = platforms.includes('PC') || (!pc.length && !phone);
  return [...new Set([...pc, ...(every ? PC_CHANNELS : []), ...(phone ? [ANDROID] : [])])];
}

const deviceOf = (places: readonly string[]): Device => (!places.includes(ANDROID) ? 'pc' : places.length > 1 ? 'both' : 'phone');

const kindOf = (channel?: string): Pack['kind'] => (channel === 'beta' || channel === 'optional' ? channel : 'release');

interface Loose extends PackFile, Named {
  device: Device;
  places: readonly string[];
  kind: Pack['kind'];
  /** 在作者的清单里排第几。 */
  at: number;
}

/** 文件就放在星枢这里，不在别的网站。 */
export const inHouse = ({ downloadUrl }: Pick<WorkshopVersionEntry, 'downloadUrl'>) => Boolean(downloadUrl?.startsWith('/api/'));

/** 文件放在别处时的下载页。放在星枢这里的、网址打不开的是空的。 */
export const awayOf = (entry: Pick<WorkshopVersionEntry, 'downloadUrl'>) => (inHouse(entry) ? '' : linkOf(entry.downloadUrl));

function toPack(files: readonly Loose[], name: string): Pack {
  const [first] = files;
  const order = (file: Loose) => PC.indexOf(file.channels[0] ?? '');
  return {
    id: first.entry.id || `${first.at}`,
    device: first.device,
    kind: first.kind,
    name,
    // 几个渠道的说明长短不一，取写得最全的那句。
    note: files.reduce((best, file) => (file.note.length > best.length ? file.note : best), ''),
    version: first.entry.version,
    date: files.reduce((last, file) => (file.entry.publishedAt > last ? file.entry.publishedAt : last), ''),
    files: [...files].sort((a, b) => order(a) - order(b)).map(({ channels, entry }) => ({ channels, entry })),
  };
}

export interface Packs {
  /** 现在该用的。 */
  now: readonly Pack[];
  /** 同一样东西的旧版本，新的在前。 */
  older: readonly Pack[];
}

/** 通过审核了。以前的投稿没有写状态，都是通过了的。 */
/** 包里的代码文件。有的投稿只给了全部文件的清单，从里面挑。 */
export const codeFilesOf = ({ dllFiles, archiveFiles }: Pick<WorkshopModItem, 'dllFiles' | 'archiveFiles'>) => (dllFiles?.length ? dllFiles : (archiveFiles ?? []).filter(({ isDll }) => isDll));

export const isApproved = (status?: string | null) => !status || status === 'approved';

/**
 * 下得到的文件。旧的投稿没有分版本，只有模组自己带的那一个。
 * 整个模组还没有上架的，只有作者和管理员打得开这一页，等着审的文件也列出来。
 */
function entriesOf(item: Sourced): WorkshopVersionEntry[] {
  const there = (entry: Pick<WorkshopVersionEntry, 'downloadUrl'>) => inHouse(entry) || Boolean(awayOf(entry));
  const versions = (item.versions ?? []).filter((entry) => there(entry) && (isApproved(entry.reviewStatus) || (entry.reviewStatus === 'pending' && !isApproved(item.status))));
  if (versions.length || !there(item)) return versions;
  const { packageFile, sizeBytes, sha256, gameVersion, platforms, downloadUrl } = item;
  return [{ version: item.version ?? '', fileName: packageFile ?? '', sizeBytes: sizeBytes ?? 0, sha256: sha256 ?? '', gameVersion: gameVersion ?? '', platforms: platforms ?? [], installKind: item.installKind ?? '', downloadUrl, publishedAt: '' }];
}

type Sourced = Pick<WorkshopModItem, 'name' | 'versions'> & Partial<Pick<WorkshopModItem, 'status' | 'version' | 'packageFile' | 'sizeBytes' | 'sha256' | 'gameVersion' | 'platforms' | 'downloadUrl'>> & { installKind?: string };

/** 有了 next，old 就不用了。正式版只由新的正式版来换，备选的只由新的备选来换；测试版转正以后，旧的测试版也不用了。 */
const replaces = (next: Loose, old: Loose) =>
  compareVersions(next.entry.version, old.entry.version) > 0 && (next.kind === old.kind || (old.kind === 'beta' && next.kind === 'release'));

/** 放进清单。版本、类型和设备都一样，渠道又不重复的，和前面的放在同一行。 */
function place(rows: Loose[][], file: Loose) {
  const row = rows.find((mates) => mates.every((mate) => (
    mate.entry.version === file.entry.version && mate.kind === file.kind && mate.device === file.device && !mate.places.some((code) => file.places.includes(code))
  )));
  if (row) row.push(file);
  else rows.push([file]);
}

/** 每一行叫什么。同一种设备的几行，名字要分得开。 */
function namesOf(rows: readonly Loose[][], modName: string): string[] {
  const firsts = rows.map(([first]) => first);
  const names = firsts.map((file) => {
    const others = firsts.filter((other) => other !== file && other.device === file.device);
    // 去掉和模组名重复的那一段以后撞名了，就写全。
    const name = others.some((other) => other.short === file.short && other.whole !== file.whole) ? file.whole : file.short;
    // 标题里看不出里面是什么的，看作者另外写的那句平台说明。
    return name || !others.length ? name : nameOf(file.entry.platformLabel ?? '', modName).short;
  });
  // 还是分不开的，照写原来的标题；标题也一样，就写文件名。
  const twin = (i: number) => firsts.some((other, j) => (
    j !== i && names[j] === names[i] && other.device === firsts[i].device && other.kind === firsts[i].kind && other.entry.version === firsts[i].entry.version
  ));
  for (const plain of [({ title }: WorkshopVersionEntry) => title?.trim(), ({ fileName }: WorkshopVersionEntry) => fileName.replace(/\.\w+$/u, '')]) {
    const same = firsts.map((_, i) => twin(i));
    firsts.forEach(({ entry }, i) => {
      if (same[i]) names[i] = plain(entry) || names[i];
    });
  }
  return names;
}

export function packsOf(item: Sourced): Packs {
  const groups = new Map<string, Loose[]>();
  entriesOf(item).forEach((entry, at) => {
    const places = placesFor(sanitizeWorkshopPlatforms(entry.platforms));
    const file: Loose = { ...nameOf(entry.title ?? '', item.name), channels: places.filter((code) => code !== ANDROID), entry, places, device: deviceOf(places), kind: kindOf(entry.channel), at };
    const key = squash(file.whole);
    groups.set(key, [...(groups.get(key) ?? []), file]);
  });

  const now: Loose[][] = [];
  const older: Loose[][] = [];
  for (const group of groups.values()) {
    const mine = { now: [] as Loose[][], older: [] as Loose[][] };
    // 在同一个版本里并排放过、只有括号里的字不同的几份（红色版、蓝色版），是不同的东西，不是新旧关系。
    const sides = new Set(group.filter((one) => group.some((two) => (
      one.note !== two.note && one.kind === two.kind && one.entry.version === two.entry.version && one.places.some((code) => two.places.includes(code))
    ))).map((one) => one.note));
    const apart = (one: Loose, two: Loose) => one.note !== two.note && sides.has(one.note) && sides.has(two.note);
    for (const file of [...group].sort((a, b) => compareVersions(b.entry.version, a.entry.version) || a.at - b.at)) {
      // 它的每个渠道都有新的了，才收到旧版本里；只剩手机还要用的通用文件，就只摆在手机那边。
      const newer = group.filter((mate) => replaces(mate, file) && !apart(mate, file));
      const left = file.places.filter((code) => !newer.some((mate) => mate.places.includes(code)));
      if (left.length) place(mine.now, { ...file, device: deviceOf(left) });
      else place(mine.older, file);
    }
    now.push(...mine.now);
    older.push(...mine.older);
  }

  const first = (row: readonly Loose[]) => Math.min(...row.map((file) => file.at));
  const named = (rows: Loose[][]) => {
    const names = namesOf(rows, item.name);
    return rows.map((row, i) => toPack(row, names[i]));
  };
  return {
    now: named(now.sort((a, b) => first(a) - first(b))),
    older: named(older.sort((a, b) => compareVersions(b[0].entry.version, a[0].entry.version) || first(a) - first(b))),
  };
}

export const fits = (pack: Pack, phone: boolean) => pack.device === 'both' || pack.device === (phone ? 'phone' : 'pc');

/** 这台设备只有一个文件可选时就是它，牌上的“下载文件”直接下载；要挑的就去下面挑。 */
export function onlyFile(packs: Packs, phone: boolean): PackFile | null {
  const mine = packs.now.filter((pack) => fits(pack, phone));
  const main = mine.filter((pack) => pack.kind === 'release');
  const pick = main.length ? main : mine;
  return pick.length === 1 && pick[0].files.length === 1 ? pick[0].files[0] : null;
}

/* -- 牌上的按钮 ------------------------------------------------------------------ */

export interface Plan {
  /** 电脑上请启动器安装。 */
  install: boolean;
  /** 只有一个文件可选，按钮直接下载它。 */
  file: PackFile | null;
  /** 有几个文件要挑，按钮带到“下载文件”那一节。 */
  pick: boolean;
  /** 文件放在别处，去作者的下载页。 */
  away: string;
  /** 没有给这台设备的文件：only-pc 只有电脑版，only-phone 只有安卓版，nothing 还没有文件。official 是手机上看官方模组。 */
  note: '' | 'official' | 'only-pc' | 'only-phone' | 'nothing';
}

export function planOf(item: Pick<WorkshopModItem, 'downloadUrl' | 'externalUrl'>, packs: Packs, { official, installable, phone }: { official: boolean; installable: boolean; phone: boolean }): Plan {
  const none: Plan = { install: false, file: null, pick: false, away: '', note: '' };
  if (official) return phone ? { ...none, note: 'official' } : { ...none, install: true };
  const mine = packs.now.filter((pack) => fits(pack, phone));
  if (mine.length) {
    const file = onlyFile(packs, phone);
    const outside = file ? awayOf(file.entry) : '';
    return { ...none, install: installable && !phone, file: outside ? null : file, pick: !file, away: outside };
  }
  if (packs.now.length) return { ...none, note: phone ? 'only-pc' : 'only-phone' };
  const away = linkOf(item.externalUrl);
  return { ...none, away, note: away ? '' : 'nothing' };
}

/* -- 更新记录 -------------------------------------------------------------------- */

export interface Update {
  version: string;
  date: string;
  title: string;
  notes: string;
}

/** 更新记录，新的在前。标题开头的版本号不重复写。只有一条、写的就是模组说明的，等于没有。 */
export function updatesOf(item: Pick<WorkshopModItem, 'changelog' | 'description'>): Update[] {
  const list = (item.changelog ?? []).map((entry) => ({
    version: entry.version.replace(/^v(?=\d)/iu, ''),
    date: entry.date,
    title: entry.title.replace(/^\s*(?:v\d+(?:\.\d+)*|\d+(?:\.\d+)+)(?:-?r\d+)?(?=[\s：:]|$)\s*[：:]?\s*/iu, '').trim(),
    notes: entry.notes.trim(),
  }));
  const said = (update: Update) => update.notes && squash(update.notes) !== squash(item.description);
  return list.length === 1 && !said(list[0]) ? [] : list;
}
