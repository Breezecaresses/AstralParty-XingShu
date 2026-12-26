import { sdkArchiveId, sdkSubmissionError, sdkTargets } from '../../../pages/extensions/sdkSubmission.ts';
import type { CreateWorkshopProjectInput } from '../../../shared/platformAccountClient.ts';
import { MAX_WORKSHOP_UPLOAD_BYTES, type WorkshopCategory, type WorkshopModItem, type WorkshopSubmitInput } from '../../../shared/workshopClient.ts';
import { pictureTrouble, sizeTrouble, textTrouble } from '../form/edits.ts';
import { archiveTrouble, COVER_LIMIT, linkTrouble, slugTrouble, tagsTrouble, tidySlug, tidyTags, versionTrouble, waitingOf } from '../mod/manage/rules.ts';
import { dayOf } from '../mod/when.ts';
import { TYPES, type TypeId } from '../mods/types.ts';
import type { Inside } from './inside.ts';

/** 投稿这一页要算的东西。只有计算，好写测试。 */

/* -- 填了一半的投稿 ---------------------------------------------------------------------- */

/** 文件从哪里来：现在上传、填写别处的下载地址、先建页面以后再传。 */
export type Way = 'file' | 'link' | 'later';

export interface Draft {
  way: Way;
  /** 选好的文件。太大、改为填写下载地址的，也留着：里面写的名字和版本还用得上。 */
  file: File | null;
  inside: Inside | null;
  link: string;
  name: string;
  text: string;
  type: TypeId | '';
  platforms: readonly string[];
  version: string;
  game: string;
  pluginId: string;
  target: string;
  cover: File | null;
  tags: string;
  slug: string;
  visibility: 'public' | 'unlisted' | 'private';
}

/** 自己动手填过的几项。换一个文件时，这几项不动。 */
export type Hand = ReadonlySet<keyof Draft>;

/** 从插件指南来的：交的一定是插件。 */
export interface Sdk {
  on: boolean;
  /** 地址里带来的插件 ID。 */
  id: string;
}

const PC = ['STEAM_CN', 'TAPTAP', 'BILIBILI', 'WEGAME'] as const;
const SDK_TAG = '星枢插件';

/** 照文件里写的，这几项应该是什么。文件里没有写的是空的。 */
function autoOf(file: File | null, inside: Inside | null, sdk: Sdk) {
  const code = sdk.on || Boolean(inside?.code);
  return {
    name: inside?.name ?? '',
    text: inside?.text ?? '',
    version: inside?.version || '1.0.0',
    pluginId: (inside?.plugin && inside.id) || sdkArchiveId(file?.name ?? '') || sdk.id,
    type: code ? ('tool' as const) : ('' as const),
    // 含代码的，只让作者勾选自己测试过的。
    platforms: code ? [] : PC,
    tags: code ? SDK_TAG : '',
  };
}

export const blank = (sdk: Sdk): Draft => ({ way: 'file', file: null, inside: null, link: '', game: '', target: '', cover: null, slug: '', visibility: 'public', ...autoOf(null, null, sdk) });

/** 换成这个文件：没有动手填过的几项照文件里写的填，上一个文件留下的也换掉。 */
export function withFile(draft: Draft, hand: Hand, file: File | null, inside: Inside | null, sdk: Sdk): Draft {
  const auto = autoOf(file, inside, sdk);
  const kept = Object.fromEntries(Object.entries(auto).filter(([key]) => !hand.has(key as keyof Draft)));
  return { ...draft, file, inside, ...kept };
}

/**
 * 含不含代码。含代码的走原来的投稿接口，由管理员审核代码；那个接口不收版本号、网址和谁能看到，表上也就不放这几项。
 * 只有下载地址的、读不出来的看不到里面，类型选“功能”的当作含代码。
 */
export const isCode = (draft: Pick<Draft, 'way' | 'inside' | 'type'>, sdk: Sdk): boolean =>
  draft.way !== 'later' && (sdk.on || (draft.inside ? draft.inside.code > 0 : draft.type === 'tool'));

/** 要不要写插件 ID。 */
export const hasId = (draft: Pick<Draft, 'way' | 'inside' | 'type'>, sdk: Sdk): boolean => isCode(draft, sdk) && (sdk.on || Boolean(draft.inside?.plugin));

/** 插件 ID 是从 plugin.json 里读到的：装到哪里由它决定，在这里改没有用。 */
export const idFixed = (draft: Pick<Draft, 'inside'>): boolean => Boolean(draft.inside?.plugin && draft.inside.id);

export const tooBig = (file: File | null): boolean => Boolean(file && file.size > MAX_WORKSHOP_UPLOAD_BYTES);

/** 选文件时给系统看的：能选哪几种。 */
export const acceptOf = (sdk: Sdk): string => (sdk.on ? '.zip' : '.zip,.xspkg,.apmm');

/** 名称和简介最多写多少字。管理页里改资料时名称也是这个数。 */
export const NAME_LIMIT = 60;
export const TEXT_LIMIT = 600;

/* -- 还差什么 ---------------------------------------------------------------------------- */

export type Spot = 'file' | 'link' | 'name' | 'type' | 'text' | 'platforms' | 'version' | 'game' | 'pluginId' | 'target' | 'cover' | 'tags' | 'slug';
export type Troubles = Partial<Record<Spot, string>>;

/** 表上从上到下的顺序，和它们的名字。 */
const SPOTS: ReadonlyArray<readonly [Spot, zh: string, en: string]> = [
  ['file', '模组文件', 'mod file'],
  ['link', '下载地址', 'download address'],
  ['name', '名称', 'name'],
  ['type', '类型', 'type'],
  ['text', '简介', 'description'],
  ['platforms', '适用平台', 'platforms'],
  ['version', '版本号', 'version'],
  ['game', '游戏版本', 'game version'],
  ['pluginId', '插件 ID', 'plugin ID'],
  ['target', '替换了什么', 'what it replaces'],
  ['cover', '预览图', 'preview picture'],
  ['tags', '标签', 'tags'],
  ['slug', '网址名', 'address'],
];

/** 收在“选填的几项”里的。 */
const TUCKED: ReadonlySet<Spot> = new Set(['cover', 'tags', 'slug']);
export const isTucked = (spot: Spot) => TUCKED.has(spot);

export const spotName = (spot: Spot, zh: boolean) => SPOTS.find(([id]) => id === spot)?.[zh ? 1 : 2] ?? '';

/** 选了什么文件：能用时是空的。太大的不在这里说，另有“填写下载地址”。 */
export function pickTrouble(file: File, sdk: Sdk, zh: boolean): string {
  if (sdk.on && !/\.zip$/iu.test(file.name)) return zh ? '请选择 pack 生成的 .zip 文件。' : 'Choose the .zip file made by pack.';
  return tooBig(file) ? archiveTrouble({ name: file.name, size: 1 }, zh) : archiveTrouble(file, zh);
}

function fileTrouble({ file, inside }: Draft, sdk: Sdk, zh: boolean): string {
  if (!file) return zh ? '请选择要上传的文件。' : 'Choose a file to upload.';
  const wrong = pickTrouble(file, sdk, zh);
  if (wrong) return wrong;
  if (tooBig(file)) return `${sizeTrouble(file.size, MAX_WORKSHOP_UPLOAD_BYTES, zh)}${zh ? '请放到 GitHub 或网盘，再填写下载地址。' : ' Put it on GitHub or a file host, then enter its address.'}`;
  if (inside?.code && !/\.zip$/iu.test(file.name)) return zh ? '含有代码的插件请使用普通的 .zip 文件。' : 'Plugins that contain code must be a plain .zip file.';
  if (sdk.on && inside && !inside.code) return zh ? '这个文件里没有插件。请选择 pack 生成的发行包。' : 'There is no plugin in this file. Choose the release ZIP made by pack.';
  return '';
}

function idTrouble({ file, pluginId, inside, way }: Draft, zh: boolean): string {
  const id = pluginId.trim();
  if (!id) return zh ? '请填写 plugin.json 里的插件 ID。' : 'Enter the plugin ID from plugin.json.';
  const fixed = idFixed({ inside });
  if (!sdkTargets(id) && fixed) {
    return zh ? '这个 ID 不符合要求：全部小写，至少两段，例如 org.me.mapnote。请修改 plugin.json 以后重新打包。' : 'This ID is not valid. Use at least two lowercase parts, such as org.me.mapnote, in plugin.json and pack it again.';
  }
  // 文件名只在读不到 plugin.json 时用来核对。另外两项各有各的说明，这里先填上能通过的。
  return sdkSubmissionError({ sdk: true, category: 'optimization', platforms: 'STEAM_CN', tags: '', targetInfo: '', pluginId: id, gameVersion: '1' }, fixed || way !== 'file' ? '' : (file?.name ?? ''), zh);
}

export function troublesOf(draft: Draft, sdk: Sdk, zh: boolean): Troubles {
  const code = isCode(draft, sdk);
  const game = draft.game.trim();
  const all: Troubles = {
    file: draft.way === 'file' ? fileTrouble(draft, sdk, zh) : '',
    link: draft.way !== 'link' ? '' : draft.link.trim() ? linkTrouble(draft.link, zh) : zh ? '请填写下载地址。' : 'Enter the download address.',
    name: textTrouble(draft.name, { least: 2, most: NAME_LIMIT }, zh),
    type: draft.type ? '' : zh ? '请选择类型。' : 'Choose a type.',
    text: textTrouble(draft.text, { least: 4, most: TEXT_LIMIT }, zh),
    platforms: draft.platforms.length ? '' : zh ? '请至少选择一个平台。' : 'Choose at least one.',
    version: code ? '' : versionTrouble(draft.version, zh),
    game: !game ? (zh ? '请填写游戏版本。' : 'Enter the game version.')
      : code && !/^[\w.-]{1,24}$/u.test(game) ? (zh ? '游戏版本只能使用数字、字母、点、连字符和下划线，最多 24 个字。' : 'Use digits, letters, dots, hyphens and underscores, up to 24 characters.')
        : textTrouble(game, { most: 24 }, zh),
    pluginId: hasId(draft, sdk) ? idTrouble(draft, zh) : '',
    target: hasId(draft, sdk) ? '' : textTrouble(draft.target, { most: 160 }, zh),
    cover: draft.cover ? pictureTrouble(draft.cover, COVER_LIMIT, zh) : '',
    tags: tagsTrouble(draft.tags, [], zh),
    slug: code ? '' : slugTrouble(draft.slug, zh),
  };
  return Object.fromEntries(Object.entries(all).filter(([, text]) => text));
}

/** 没有填好的几项，照表上的顺序。 */
export const missing = (troubles: Troubles): Spot[] => SPOTS.map(([id]) => id).filter((id) => troubles[id]);

const COUNT = ['', '一', '两', '三', '四', '五', '六', '七', '八', '九', '十'];

/** 表上面的大标题。 */
export function headline(left: number, way: Way, zh: boolean): string {
  if (left) return zh ? `还差${COUNT[left] ?? ` ${left} `}项。` : `${left} thing${left === 1 ? '' : 's'} left.`;
  if (way === 'later') return zh ? '可以建立页面了。' : 'Ready to create the page.';
  return zh ? '可以投稿了。' : 'Ready to send.';
}

/* -- 文件那一条上写什么 -------------------------------------------------------------------- */

export function insideWords(inside: Inside | null, zh: boolean): string {
  if (!inside) return zh ? '看不到里面有什么，请照实际内容填写。' : 'Its contents could not be read, so fill the form in yourself.';
  const { code, packs, files } = inside;
  if (code) return zh ? `里面有 ${code} 个代码文件，由管理员审核代码。` : `It has ${code} code file${code === 1 ? '' : 's'}, which an admin will review.`;
  if (packs) return zh ? `里面有 ${packs} 个资源包。` : `It has ${packs} asset bundle${packs === 1 ? '' : 's'}.`;
  return zh ? `里面有 ${files} 个文件。` : `It has ${files} file${files === 1 ? '' : 's'}.`;
}

/** 替作者填好了哪几项。没有时是空的。 */
export function filledWords(draft: Draft, hand: Hand, sdk: Sdk, zh: boolean): string {
  const { inside } = draft;
  if (!inside) return '';
  const got: Spot[] = [];
  if (inside.name && !hand.has('name')) got.push('name');
  if (inside.text && !hand.has('text')) got.push('text');
  if (inside.version && !hand.has('version') && !isCode(draft, sdk)) got.push('version');
  if (hasId(draft, sdk) && idFixed(draft)) got.push('pluginId');
  if (!got.length) return '';
  const names = got.map((spot) => spotName(spot, zh));
  const last = names.pop() ?? '';
  if (!zh) return `Filled in from the file: ${[...names, last].join(', ')}.`;
  const list = names.length ? `${names.join('、')}和${last}` : last;
  return `${list}${/\w$/u.test(list) ? ' ' : ''}已经照文件里写的填好。`;
}

/* -- 页面网址 ---------------------------------------------------------------------------- */

const slugFrom = (text: string) => {
  const slug = tidySlug(text).replace(/[^a-z0-9_-]+/gu, '-').replace(/^[-_]+|[-_]+$/gu, '').slice(0, 42);
  return slug.length > 1 ? slug : '';
};

/** 替作者想一个网址：照包里写的编号、名称、文件名的顺序找能用的，都没有就用 spare。 */
export function slugFor({ inside, name, file }: Pick<Draft, 'inside' | 'name' | 'file'>, spare: string): string {
  return slugFrom(inside?.id.split('.').pop() ?? '') || slugFrom(name) || slugFrom((file?.name ?? '').replace(/(?:[-_ ]*v?\d+(?:\.\d+)+)?\.\w+$/iu, '')) || spare;
}

/**
 * 没有动手填过的两项，跟着别的变：网址名照名称和文件想一个；含代码的不替作者勾平台，只勾自己测试过的。
 * 插件 ID 读到了就一定用文件里的：先前动手填过的可能不一样，那一格这时又不能改。
 */
export function followed(draft: Draft, hand: Hand, sdk: Sdk, spare: string): Draft {
  return {
    ...draft,
    slug: hand.has('slug') ? draft.slug : slugFor(draft, spare),
    platforms: hand.has('platforms') || !isCode(draft, sdk) ? draft.platforms : [],
    pluginId: idFixed(draft) ? draft.inside?.id ?? '' : draft.pluginId,
  };
}

/* -- 交给服务器的东西 ---------------------------------------------------------------------- */

const categoryOf = (type: TypeId | '') => (TYPES.find(({ id }) => id === type)?.category ?? 'optimization') as Exclude<WorkshopCategory, 'all'>;

/** 含代码的：原来的投稿接口。 */
export function toSubmit(draft: Draft, sdk: Sdk, author: string, token: string): WorkshopSubmitInput {
  return {
    name: draft.name,
    author,
    category: categoryOf(draft.type),
    description: draft.text,
    tags: tidyTags(draft.tags).join(','),
    targetInfo: hasId(draft, sdk) ? sdkTargets(draft.pluginId.trim()) : draft.target,
    gameVersion: draft.game,
    platforms: draft.platforms.join(','),
    externalUrl: draft.way === 'link' ? draft.link : '',
    archiveFile: draft.way === 'file' ? draft.file : null,
    previewFile: draft.cover,
    token,
  };
}

/** 其余的：直接建立页面，可以自己定网址、谁能看到和版本号。 */
export function toCreate(draft: Draft): CreateWorkshopProjectInput {
  return {
    category: categoryOf(draft.type),
    name: draft.name,
    slug: tidySlug(draft.slug),
    visibility: draft.visibility,
    description: draft.text,
    tags: tidyTags(draft.tags).join(','),
    targetInfo: draft.target,
    gameVersion: draft.game,
    version: draft.version,
    platforms: draft.platforms.join(','),
    externalUrl: draft.way === 'link' ? draft.link : '',
    archiveFile: draft.way === 'file' ? draft.file : null,
    previewFile: draft.cover,
  };
}

/** 服务器只回一句话。照话里说的是哪一样，写到那一格下面；认不出来的写在按钮旁边。 */
export function spotOf(said: string, code: boolean): Spot | null {
  // 整个请求太大时，那句话里也有“图片”，说的不是预览图。
  if (/体积过大/u.test(said)) return null;
  if (!code && /网址|slug|标识/iu.test(said)) return 'slug';
  if (/游戏版本/u.test(said)) return 'game';
  if (!code && /版本号/u.test(said)) return 'version';
  if (/预览图|封面|图片/u.test(said)) return 'cover';
  if (/标签/u.test(said)) return 'tags';
  if (/名称/u.test(said) && !/文件名称/u.test(said)) return 'name';
  if (/简介|说明至少|描述/u.test(said)) return 'text';
  return null;
}

/* -- 正在审核的 --------------------------------------------------------------------------- */

/** 等着审核；没有通过；已经上架，新版本等着审核；已经上架，新版本没有通过；被管理员下架了。 */
export type Stage = 'review' | 'refused' | 'update' | 'updateRefused' | 'down';

type Stated = Pick<WorkshopModItem, 'status' | 'versions' | 'pendingVersionCount' | 'reviewNote' | 'version' | 'submittedAt' | 'visibility'>;

const newestOf = (item: Stated) => [...(item.versions ?? [])].sort((a, b) => Date.parse(b.publishedAt) - Date.parse(a.publishedAt))[0];

/** 有没有要留意的审核。没有的返回 null，它们在“我的模组”里。 */
export function stageOf(item: Stated): Stage | null {
  if (item.status === 'pending') return 'review';
  if (item.status === 'rejected') return 'refused';
  if (item.status === 'unpublished') return 'down';
  if (item.status && item.status !== 'approved') return null;
  if (waitingOf(item)) return 'update';
  return newestOf(item)?.reviewStatus === 'rejected' ? 'updateRefused' : null;
}

/** 改好以后上传新版本就会重新审核的。 */
export const isRefused = (stage: Stage) => stage === 'refused' || stage === 'updateRefused';

/** 要作者留意的，排在前面。 */
export const isBad = (stage: Stage) => isRefused(stage) || stage === 'down';

/** 三小格写什么，现在在第几格：交了、现在怎么样、然后；下架的，现在是最后一格。 */
export function stepsOf(stage: Stage, zh: boolean): { words: readonly [string, string, string]; at: number } {
  if (stage === 'down') return { words: zh ? ['已投稿', '已上架', '已下架'] : ['Sent', 'Went live', 'Taken down'], at: 2 };
  const update = stage === 'update' || stage === 'updateRefused';
  const now = { review: ['审核中', 'In review'], refused: ['未通过', 'Not approved'], update: ['新版本审核中', 'Update in review'], updateRefused: ['新版本未通过', 'Update not approved'] }[stage];
  return { words: zh ? [update ? '已上传' : '已投稿', now[0], update ? '更新' : '上架'] : [update ? 'Uploaded' : 'Sent', now[1], update ? 'Updated' : 'Live'], at: 1 };
}

/** 名字下面的一句话。 */
export function lineOf(item: Stated, stage: Stage, zh: boolean): string {
  const noted = (note: string | undefined, otherwise = zh ? '修改以后上传新版本，会重新审核。' : 'Upload a new version once it is fixed and it will be reviewed again.') => {
    const text = note?.trim();
    return text ? (zh ? `审核说明：${text}` : `Reviewer’s note: ${text}`) : otherwise;
  };
  if (stage === 'refused') return noted(item.reviewNote);
  if (stage === 'updateRefused') return noted(newestOf(item)?.reviewNote);
  if (stage === 'down') return noted(item.reviewNote, zh ? '现在只有你和管理员能看到。' : 'Only you and the admins can see it now.');
  if (stage === 'review') {
    const day = item.submittedAt ? dayOf(item.submittedAt, zh) : '';
    const alone = item.visibility === 'private';
    if (zh) return `${day && `${day}投稿。`}${alone ? '设为只有你和管理员能看到。' : '通过以后，其他人才能看到和下载。'}`;
    return `${day && `Sent ${day}. `}${alone ? 'Set to be seen by you and the admins only.' : 'Others will see it once it is approved.'}`;
  }
  const waiting = (item.versions ?? []).filter((version) => version.reviewStatus === 'pending');
  const one = waiting.length === 1 ? waiting[0] : null;
  const day = one ? dayOf(one.publishedAt, zh) : '';
  const now = item.version?.trim();
  if (zh) return `${one ? `${day}上传了 ${one.version}。` : `有 ${waitingOf(item)} 个新版本等待审核。`}玩家现在下载到的${now ? `是 ${now}` : '仍是原来的版本'}。`;
  return `${one ? `${one.version} was uploaded${day && ` on ${day}`}. ` : `${waitingOf(item)} new versions are waiting. `}Players still get ${now || 'the current version'}.`;
}
