import { createContext, useCallback, useContext, useEffect, useLayoutEffect, useMemo, useRef, useState, type ButtonHTMLAttributes, type FocusEvent, type KeyboardEvent, type ReactNode } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { replayChipIcon } from '../../../../pages/player/replay/replayChipIcons';
import {
  useEncyclopediaModOverrides,
  useModTexturePreview,
  type EncyclopediaAssetOverride,
} from '../../../../shared/encyclopediaMods';
import { steamAnimatedEmoteUrl } from '../../../../shared/gameEmotes';
import { gameCatalog, libraryCharacterName, plainGameText } from '../../../../shared/gameLibrary';
import type { LibraryAltArt, LibraryCard, LibraryCharacter } from '../../../../shared/gameLibrary';
import statusTable from '../../../../shared/gameStatuses.generated.json' with { type: 'json' };
import { assetUrl, installedArtworkUrl, isTauriRuntime } from '../../../../shared/runtime';
import { Choice } from '../../controls';
import { useLaunch } from '../../launchController';
import { Found } from '../../ModRows';
import { SearchBox } from '../../SearchBox';
import { useCameBack } from '../../trail';
import '../data.css';
import './codex.css';

/**
 * 四本图鉴（角色、卡牌、筹码、地图与场地）共用的东西：
 *
 * - 同一个页头：标题；换一本；筛选、搜索、数量。四页的位置和高度一样，换一本时那一排不动。
 * - 一个搜索框管四本：搜的时候，换书的那一排写着每本各有几条，找错了本子也知道该去哪本。
 * - 一面格子：Tab 只停一次，方向键在格子间走；右边是选中那一条的详情。
 */

// -- 图 ------------------------------------------------------------------------

// 原图和模组图要用同一份游戏。只订阅目录，启动进度和进程状态变化不用重画每一格。
export const ArtInstallation = createContext<string | undefined>(undefined);
const ArtInSide = createContext(false);

/** 图鉴里的一张游戏图。读不到图时退回名字首字的方块。 */
export function GameArt({ asset, name, className = '' }: { asset?: string; name: string; className?: string }) {
  const installationId = useContext(ArtInstallation);
  const raw = asset ? gameCatalog.assets[asset] : '';
  // 启动器里的图直接读装好的游戏。开发时在浏览器里预览没有游戏可读，退回仓库里自带的那份。
  const preview = import.meta.env.DEV && !isTauriRuntime() && asset ? `/catalog/${asset}.webp` : '';
  const src = asset ? installedArtworkUrl(asset, installationId) || steamAnimatedEmoteUrl(asset) || (raw ? assetUrl(raw, installationId) : '') || preview : '';
  const [failed, setFailed] = useState('');
  if (!src || failed === src) {
    return (
      <span className={`xs-art xs-art--missing ${className}`} role="img" aria-label={name}>
        {[...name.trim()][0] || '？'}
      </span>
    );
  }
  return <img className={`xs-art ${className}`} src={src} alt={name} loading="lazy" onError={() => setFailed(src)} />;
}

/** 这一类图鉴里，哪些图被装着的模组换掉了。 */
export function useArtMods(kind: 'character' | 'card' | 'chip' | 'map') {
  const { installationId, target: { channel } } = useLaunch();
  // 外壳已核过目录。所选渠道暂无目录时用原图，不能拿其他渠道的模组垫底。
  const data = useEncyclopediaModOverrides(kind, installationId);
  const [showMod, setShowMod] = useKept('mod-art', true);
  const [onlyReplaced, setOnlyReplaced] = useKept(`${kind}s.replaced`, false);
  const { overridesByAsset, overridesByEntity } = data;
  /** 先按图片名找，再按条目编号找；开着的模组优先。按编号会找到它的任何一张图（头像、表情也算），要画出来的那张只按图片名找。 */
  const pick = useCallback(
    (entityId: number | string | null, ...assets: Array<string | undefined>): EncyclopediaAssetOverride | null => {
      let first: EncyclopediaAssetOverride | undefined;
      for (const asset of assets) {
        if (!asset) continue;
        const entries = overridesByAsset.get(asset.toLowerCase());
        first ??= entries?.[0];
        const enabled = entries?.find(entry => entry.enabled);
        if (enabled) return enabled;
      }
      const byId = entityId != null ? overridesByEntity.get(String(entityId)) : undefined;
      return byId?.find(entry => entry.enabled) ?? first ?? byId?.[0] ?? null;
    },
    [overridesByAsset, overridesByEntity],
  );
  return useMemo(() => ({
    // 原图地址也随渠道变化，即便两个渠道都还没有登记目录。
    channel,
    installationId,
    replacedCount: data.replacedCount,
    showMod,
    setShowMod,
    onlyReplaced: onlyReplaced && data.replacedCount > 0,
    setOnlyReplaced,
    pick,
  }), [channel, installationId, data.replacedCount, showMod, setShowMod, onlyReplaced, setOnlyReplaced, pick]);
}
export type ArtMods = ReturnType<typeof useArtMods>;

/**
 * 有图被模组换过时才出现：看模组的图还是原版的图，要不要只看换过的。
 * 哪些图被换过要过一会儿才读到，所以放在换书那一排的右端，出现时别的东西不用让位置。
 * count 数的是格子，和筛出来的条数对得上：几张卡共用一张图，换一张就都算。不给 count 就只能换着看。
 */
export function ModArtBar({ mods, count, unit, zh }: { mods: ArtMods; count?: number; unit?: string; zh: boolean }) {
  if (count === 0 && !mods.onlyReplaced) return null;
  return (
    <div className="xs-codex-mods">
      <Choice
        label={zh ? '图片来源' : 'Which art'}
        value={mods.showMod ? 'mod' : 'game'}
        options={[
          ['mod', zh ? '模组图片' : 'Mod'],
          ['game', zh ? '原版图片' : 'Original'],
        ]}
        onChange={(next) => mods.setShowMod(next === 'mod')}
      />
      {count !== undefined && (
        <button
          type="button"
          className="xs-btn xs-btn--outline"
          aria-pressed={mods.onlyReplaced}
          title={zh ? '图片被你安装的模组替换过的，已停用的模组也算在内' : 'Entries whose art your mods replace, including mods that are turned off'}
          onClick={() => mods.setOnlyReplaced(!mods.onlyReplaced)}
        >
          {zh ? `只看已替换的 ${count} ${unit}` : `Replaced (${count})`}
        </button>
      )}
    </div>
  );
}

/**
 * 详情里的一句话：这张图是哪个模组换的。other：换的不是眼前这张，是这个角色的头像、表情或别的皮肤。
 * showing：眼前摆着的就是模组的图。模组停用着也能看，这时要说清游戏里还不是这样。
 */
export function ModNote({
  override,
  other,
  showing,
  zh,
}: {
  override: EncyclopediaAssetOverride | null;
  other?: EncyclopediaAssetOverride | null;
  showing: boolean;
  zh: boolean;
}) {
  const mod = override ?? other;
  if (!mod) return null;
  const what = override ? (zh ? '这张图' : 'this image') : zh ? '这个角色的其他图片' : 'other art of this character';
  return (
    <p className="xs-muted xs-small">
      {mod.enabled
        ? zh ? `${what}已被模组“${mod.modName}”替换。` : `The mod “${mod.modName}” replaces ${what}.`
        : override && showing
          ? zh ? `这是模组“${mod.modName}”替换后的样子。它当前已停用，游戏内仍显示原版图片。` : `This is how the mod “${mod.modName}” changes it. It is turned off, so the game still shows the original.`
          : zh ? `模组“${mod.modName}”会替换${what}，但当前已停用。` : `The mod “${mod.modName}” replaces ${what}, but it is turned off.`}
    </p>
  );
}

// 预读距离要从真正的滚动区算起。只给窗口加边距时，外壳会先把下一行裁掉。
const artVisibility = new Map<Element | null | 'detail', {
  observer: IntersectionObserver;
  listeners: Map<Element, (near: boolean) => void>;
}>();
function observeArtIn(root: Element | null | 'detail', element: Element, notify: (near: boolean) => void) {
  let group = artVisibility.get(root);
  if (!group) {
    const listeners = new Map<Element, (near: boolean) => void>();
    // scrollMargin 同时作用于外壳和嵌套的详情栏，不再叠加 rootMargin。
    const options = root === 'detail' ? {} : root && 'scrollMargin' in IntersectionObserver.prototype
      ? { root, scrollMargin: '220px' } : { root, rootMargin: '220px' };
    const observer = new IntersectionObserver(entries => {
      for (const entry of entries) listeners.get(entry.target)?.(entry.isIntersecting);
    }, options);
    group = { observer, listeners };
    artVisibility.set(root, group);
  }
  const { observer, listeners } = group;
  listeners.set(element, notify);
  observer.observe(element);
  return () => {
    listeners.delete(element);
    observer.unobserve(element);
    if (!listeners.size) {
      observer.disconnect();
      artVisibility.delete(root);
    }
  };
}

// 旧版 WebView 不认识 scrollMargin。详情栏的内容加载或窗口变窄后才可能需要单独滚动。
const artSides = new Map<Element, { resize: ResizeObserver; updates: Set<() => void> }>();
function observeArt(element: Element, notify: (near: boolean) => void, visibleDetail?: (visible: boolean) => void) {
  // 详情大图只有在眼前才优先。皮肤格也会预览停用的模组，不能仅按 preview 标记判断。
  const detail = visibleDetail && element.closest('.xs-codex-figure') ? visibleDetail : undefined;
  if (typeof IntersectionObserver === 'undefined') {
    notify(true);
    detail?.(true);
    return;
  }
  const stop = observeNear(element, notify);
  if (!detail) return stop;
  const stopDetail = observeArtIn('detail', element, detail);
  return () => { stopDetail(); stop(); };
}
function observeNear(element: Element, notify: (near: boolean) => void) {
  const shell = element.closest('.xs-shell-content');
  const side = !('scrollMargin' in IntersectionObserver.prototype) && element.closest('.xs-codex-side');
  if (!side) return observeArtIn(shell, element, notify);
  const currentRoot = () => side.clientHeight > 0 && side.scrollHeight > side.clientHeight ? side : shell;
  let root = currentRoot();
  let stop = observeArtIn(root, element, notify);
  if (typeof ResizeObserver === 'undefined') return stop;
  const update = () => {
    const next = currentRoot();
    if (root === next) return;
    stop();
    root = next;
    stop = observeArtIn(root, element, notify);
  };
  let watch = artSides.get(side);
  if (!watch) {
    const updates = new Set<() => void>();
    const resize = new ResizeObserver(() => updates.forEach(check => check()));
    watch = { resize, updates };
    artSides.set(side, watch);
    resize.observe(side);
  }
  const { resize, updates } = watch;
  updates.add(update);
  return () => {
    stop();
    updates.delete(update);
    if (!updates.size) {
      resize.disconnect();
      artSides.delete(side);
    }
  };
}

function ReplacedArt({
  installationId,
  override,
  preview,
  asset,
  name,
  className,
}: {
  installationId: string;
  override: EncyclopediaAssetOverride;
  preview: boolean;
  asset?: string;
  name: string;
  className?: string;
}) {
  const host = useRef<HTMLSpanElement>(null);
  // 换选时只让详情大图先看缓存。皮肤墙也传 preview，详情栏里的相关卡牌则是缩略图。
  const inSide = useContext(ArtInSide);
  const [near, setNear] = useState<boolean | 'cached'>(inSide && preview ? 'cached' : false);
  const [visibleDetail, setVisibleDetail] = useState(false);
  // 模组的图要从游戏文件里现解，滚到附近才去读。
  useEffect(() => {
    if (host.current) return observeArt(host.current, setNear, setVisibleDetail);
  }, []);
  const { src } = useModTexturePreview(installationId, override, near, visibleDetail);
  return (
    <span ref={host} className="xs-art-host">
      {src ? <img className={`xs-art ${className ?? ''}`} src={src} alt={name} loading="lazy" /> : <GameArt asset={asset} name={name} className={className} />}
    </span>
  );
}

/**
 * 一张可能被模组换过的图。模组开着、又选了“看模组的图”时显示模组的那张。
 * preview：右边的详情里，模组停用着也画它的图，好看清启用以后会变成什么样；左边那一面还是照游戏里现在的样子。
 */
export function ModArt({
  mods,
  override,
  asset,
  name,
  className,
  preview = false,
}: {
  mods: ArtMods;
  override: EncyclopediaAssetOverride | null;
  asset?: string;
  name: string;
  className?: string;
  preview?: boolean;
}) {
  if (override && (override.enabled || preview) && mods.showMod && mods.installationId) {
    return <ReplacedArt installationId={mods.installationId} override={override} preview={preview} asset={asset} name={name} className={className} />;
  }
  return <GameArt asset={asset} name={name} className={className} />;
}

// -- 四本里都有什么 --------------------------------------------------------------

export type CodexCharacter = LibraryCharacter & {
  pvePotential?: {
    id?: number;
    description?: string;
    skills?: Array<{ id: number; name: string; description: string }>;
    requiredLevel?: number;
    materials?: Record<string, number>;
  } | null;
};
export type AltArt = LibraryAltArt & { video?: string; spine?: string };
export type CodexChip = {
  id: number;
  name: string;
  description: string;
  image: string;
  quality?: number;
  qualityName?: string;
  typeName?: string;
  tags?: Array<number | string>;
};
export type CodexMap = {
  id: number;
  name: string;
  description?: string;
  galleryDescription?: string;
  image?: string;
  sceneImage?: string;
  modeIds?: number[];
  galleryTypes?: number[];
  specialChipIds?: number[];
  difficulties?: Array<{
    index?: number;
    name?: string;
    description?: string;
    turnLimit?: number;
    monsters?: Array<{ id: number; name: string; title: string }>;
  }>;
};
export type CodexMode = { id: number; name: string; description?: string; rules?: string[] | string; mapIds?: number[]; visible?: boolean };

const catalog = gameCatalog as unknown as { chips?: CodexChip[]; maps: CodexMap[]; modes: CodexMode[] };
export const characters = gameCatalog.characters as CodexCharacter[];
export const cards = gameCatalog.cards;
export const altArts = gameCatalog.altArts as AltArt[];
export const chips = catalog.chips ?? [];
export const maps = catalog.maps.filter((map) => map.name && map.image && map.galleryTypes?.length);
export const modes = catalog.modes.filter((mode) => mode.visible !== false && mode.name);
export const effects = gameCatalog.mutators;
export const cardById = new Map(cards.map((card) => [card.id, card]));
export const rulesOf = (mode: CodexMode) => (Array.isArray(mode.rules) ? mode.rules.join('\n') : mode.rules) || '';
/** 一张地图里会遇到谁：各个难度合在一起，不重复。 */
const monstersOf = (map: CodexMap) => [...new Set(map.difficulties?.flatMap((level) => level.monsters?.map((monster) => monster.name || monster.title) ?? []))];

// -- 说明文字 ------------------------------------------------------------------

/** 技能里按编号提到的状态：名字，以及它是什么意思。 */
const statuses = statusTable.statuses as unknown as Record<string, [name: string, note: string] | undefined>;

type Mention = { book: Book; id: number; name: string };
function uniqueNames(rows: Array<{ id: number; name: string }>) {
  const index = new Map<string, number | null>();
  for (const { id, name } of rows) index.set(name, index.has(name) ? null : id);
  return index;
}
const namedCards = uniqueNames(cards);
const namedChips = uniqueNames(chips);

/**
 * 把游戏原文切成一段段文字和一个个提到的卡牌、筹码。
 *
 * 技能里提到的东西写的是编号（[Astral=Card:20027][/Astral]，偶尔一次写好几个，用 | 隔开），直接显示出来没人看得懂，换成名字；查不到名字的照实写编号，不猜。
 * 别处写成“1张【毒牙】”“筹码【电击枪】”的，也认得出是哪一张。
 */
function pieces(text: string): Array<string | Mention> {
  const parts: Array<string | Mention> = [];
  const said = /\[Astral=(\w+):([\d|]+)\]([^[]*)\[\/Astral\]|(张|筹码)【([^】]+)】/g;
  let from = 0;
  for (let hit = said.exec(text); hit; hit = said.exec(text)) {
    const [whole, kind, id, inner, before, name] = hit;
    const lead = text.slice(from, hit.index);
    if (before) {
      const found = (before === '张' ? namedCards : namedChips).get(name) ?? null;
      parts.push(lead + before, found === null ? `【${name}】` : { book: before === '张' ? 'cards' : 'chips', id: found, name });
    } else {
      const card = kind === 'Card' ? cardById.get(Number(id)) : undefined;
      const status = kind === 'Buff' ? statuses[id]?.[0] : undefined;
      parts.push(lead, card ? { book: 'cards', id: card.id, name: card.name } : status ? `【${status}】` : inner.trim() || `【${kind === 'Buff' ? '状态' : '条目'} ${id}】`);
    }
    from = hit.index + whole.length;
  }
  parts.push(text.slice(from));
  return parts.filter((part) => part !== '');
}

/** 游戏配置里的说明文字：去掉颜色之类的标记，保留换行。 */
export function gameText(text?: string): string {
  return pieces(plainGameText(text || '').trim())
    .map((part) => (typeof part === 'string' ? part : `【${part.name}】`))
    .join('');
}

/** 筹码的效果里有四个状态是用小图标写的，去掉标记就只剩“获得4。”，换成它们的名字。 */
export const chipText = (chip: CodexChip) => replayChipIcon({ id: chip.id, name: chip.name }).text;

/** 卡牌里个别图标查不到名字，留一个方块占着，好过句子缺一截。 */
export const cardText = (card: LibraryCard) => card.description.replace(/<img\b[^>]*>/gi, '◆');

/** 一段说明里按编号提到的状态各是什么意思。有的状态在游戏里只把名字又写了一遍，那样的不列。 */
function statusesIn(text: string): Map<string, string> {
  const notes = new Map<string, string>();
  for (const [, id] of text.matchAll(/\[Astral=Buff:(\d+)\]/g)) {
    const [name, note] = statuses[id] ?? ['', ''];
    if (note && !note.endsWith(name)) notes.set(name, note);
  }
  return notes;
}

/** 左边是什么，右边是多少。 */
export function Fact({ name, children }: { name: string; children: ReactNode }) {
  return (
    <p className="xs-codex-fact">
      <span>{name}</span>
      {children}
    </p>
  );
}

/**
 * 详情里的一段说明。提到的卡牌和筹码能点过去看；except 是正在看的这一条，提到它自己时不用能点。
 * 提到的状态在下面写出它的意思：只看见一个名字，还是不知道这个技能做了什么。before 是上面已经放着的说明，那里解释过的不再写一遍。
 */
export function GameProse({
  text,
  empty,
  needle = '',
  except,
  before = '',
}: {
  text?: string;
  empty?: string;
  needle?: string;
  except?: number;
  before?: string;
}) {
  const clean = plainGameText(text || '').trim();
  if (!clean) return empty ? <p className="xs-codex-text xs-muted">{empty}</p> : null;
  const told = statusesIn(before);
  return (
    <>
      <p className="xs-codex-text">
        {pieces(clean).map((part, index) =>
          typeof part === 'string' || part.id === except ? (
            <Found key={index} text={typeof part === 'string' ? part : `【${part.name}】`} needle={needle} />
          ) : (
            <Goto key={index} book={part.book} id={part.id} className="xs-link xs-inline-link">
              {part.name}
            </Goto>
          ),
        )}
      </p>
      {[...statusesIn(clean)].map(
        ([name, note]) =>
          told.get(name) !== note && (
            <Fact key={name} name={name}>
              {note}
            </Fact>
          ),
      )}
    </>
  );
}

// -- 四本共用的搜索 --------------------------------------------------------------

type Book = 'characters' | 'cards' | 'chips' | 'maps';
type Part = 'character' | 'card' | 'art' | 'chip' | 'map' | 'mode' | 'effect';
/** 每一类里搜到了谁。值是提到它的那句说明；名字就对上的是空串。 */
type Hits = Record<Part, Map<number, string>>;

const BOOKS: Array<{ id: Book; zh: string; en: string; parts: Part[] }> = [
  { id: 'characters', zh: '角色', en: 'Characters', parts: ['character'] },
  { id: 'cards', zh: '卡牌', en: 'Cards', parts: ['card', 'art'] },
  { id: 'chips', zh: '筹码', en: 'Chips', parts: ['chip'] },
  { id: 'maps', zh: '地图与场地', en: 'Maps', parts: ['map', 'mode', 'effect'] },
];
const sum = (hits: Hits, parts: Part[]) => parts.reduce((all, part) => all + hits[part].size, 0);

interface Line {
  part: Part;
  id: number;
  names: string[];
  texts: string[];
}
type SearchLine = Line & { lower: string[] };
let lines: SearchLine[] | null = null;

function everything(): SearchLine[] {
  lines ??= [
    ...characters.map((one): Line => ({
      part: 'character',
      id: one.id,
      names: [libraryCharacterName(one), one.title],
      texts: [...one.skills, ...one.pveSkills, ...(one.pvePotential?.skills ?? [])].map((skill) => `${skill.name}：${gameText(skill.description)}`),
    })),
    ...cards.map((one): Line => ({ part: 'card', id: one.id, names: [one.name, one.number], texts: [gameText(cardText(one))] })),
    ...altArts.map((one): Line => ({ part: 'art', id: one.id, names: [one.name, cardById.get(one.cardId)?.name ?? ''], texts: [] })),
    ...chips.map((one): Line => ({ part: 'chip', id: one.id, names: [one.name], texts: [chipText(one)] })),
    ...maps.map((one): Line => ({ part: 'map', id: one.id, names: [one.name], texts: [gameText(one.description), monstersOf(one).join('、')] })),
    ...modes.map((one): Line => ({ part: 'mode', id: one.id, names: [one.name], texts: [gameText(one.description), gameText(rulesOf(one))] })),
    ...effects.map((one): Line => ({ part: 'effect', id: one.id, names: [one.name], texts: [gameText(one.description)] })),
  ].map(line => ({ ...line, names: line.names.map(loose), lower: line.texts.map(text => text.toLowerCase()) }));
  return lines;
}

/** 名字里的标点和空格常常被省掉：搜“符卡福”也要找得到“符卡-福”。 */
const loose = (text: string) => text.toLowerCase().replace(/[\s\-—·・：:“”"'()（）【】]/g, '');

function search(needle: string): Hits {
  const hits: Hits = { character: new Map(), card: new Map(), art: new Map(), chip: new Map(), map: new Map(), mode: new Map(), effect: new Map() };
  const bare = loose(needle);
  for (const line of everything()) {
    if (String(line.id) === needle || (bare && line.names.some(name => name.includes(bare)))) {
      hits[line.part].set(line.id, '');
      continue;
    }
    const index = line.lower.findIndex(entry => entry.includes(needle));
    if (index >= 0) hits[line.part].set(line.id, line.texts[index]);
  }
  return hits;
}

/** 只留搜到的，名字对上的在前，只在说明里提到的在后。没在搜索时原样返回。 */
export function ranked<T extends { id: number }>(rows: T[], hits?: Map<number, string>): T[] {
  if (!hits) return rows;
  const names: T[] = [], mentioned: T[] = [];
  for (const row of rows) {
    const match = hits.get(row.id);
    if (match !== undefined) (match ? mentioned : names).push(row);
  }
  return names.concat(mentioned);
}

/** 搜了什么、各本筛选到哪、选中了谁。换一本或者返回来时还是原样，从数据页重新进来就从头开始。只在这次打开期间记着。 */
const kept = new Map<string, unknown>();
/** 上一次换书是不是用键盘点的。 */
let byKeyboard = false;
/** 点名去另一本时，那边的搜索从头来；离开的这一页搜的是什么，另记在这个名字下，返回时还给它。 */
const saidOn = (pathname: string) => `said ${pathname}`;

export function useKept<T>(key: string, first: T) {
  const [value, setValue] = useState<T>(() => (kept.has(key) ? (kept.get(key) as T) : first));
  useEffect(() => {
    kept.set(key, value);
  }, [key, value]);
  return [value, setValue] as const;
}

/** 某一本的筛选从头来：带着搜索，或者点名要看某一条过去时，原来的筛选可能正好把它挡住。 */
function clearFilters(book: Book) {
  for (const key of [...kept.keys()]) if (key.startsWith(`${book}.`)) kept.delete(key);
}

interface Arrival {
  /** 从另一本图鉴过来的。 */
  xsBook?: boolean;
  /** 点名要看哪一条。 */
  xsPick?: number;
}

export function useCodex(book: Book) {
  const { zh, installationId } = useLaunch();
  const { pathname, state } = useLocation();
  const arrival = state as Arrival | null;
  const cameBack = useCameBack();
  const [sibling] = useState(() => {
    // 要赶在下面读记住的东西之前。
    if (!cameBack && !arrival?.xsBook) kept.clear();
    const said = saidOn(pathname);
    if (cameBack && kept.has(said)) kept.set('query', kept.get(said));
    kept.delete(said);
    return Boolean(arrival?.xsBook) && !cameBack;
  });
  const [query, setQuery] = useKept('query', '');
  const needle = query.trim().toLowerCase();
  const hits = useMemo(() => (needle ? search(needle) : null), [needle]);
  return { book, zh, installationId, sibling, query, setQuery, needle, hits };
}
type Codex = ReturnType<typeof useCodex>;

/** 点名去看另一本里的某一条：技能里提到的卡牌、筹码所属的地图。 */
export function Goto({ book, id, className, children }: { book: Book; id: number; className?: string; children: ReactNode }) {
  const { pathname } = useLocation();
  const there = `/player/${book}`;
  return (
    <Link
      className={className}
      to={book === 'characters' ? `${there}?id=${id}` : there}
      state={{ xsBook: true, xsPick: id } satisfies Arrival}
      onClick={() => {
        // 同一本里点名，页面没有换掉，用不着还。连点两下时，第二下已经没有词可记了，留着第一下记的。
        if (there !== pathname && kept.has('query')) kept.set(saidOn(pathname), kept.get('query'));
        clearFilters(book);
        kept.delete('query');
      }}
    >
      {children}
    </Link>
  );
}

/**
 * 点名过来的，打开那一条（open）；换一本再换回来的，左边滚到还记着的那一条（stay）。
 * 返回来的都不算，那时要停在离开时的样子，由外壳滚回去。
 */
export function usePicked(open: (id: number) => void, stay: () => void) {
  const { state, key } = useLocation();
  const cameBack = useCameBack();
  const arrival = cameBack ? null : (state as Arrival | null);
  useEffect(() => {
    if (arrival?.xsPick !== undefined) open(arrival.xsPick);
    // 用键盘换过来的，焦点停在换书的那一排，不能把它滚出去；按 Tab 进到格子里，停的就是记着的那一格。
    else if (arrival?.xsBook && !document.activeElement?.closest('.xs-codex-nav')) stay();
    // 只在过来的那一下做；同一本里再点名一次，地址的 key 会变。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key]);
}

// -- 页头 ----------------------------------------------------------------------

/** 换一本：样子和顶栏的导航一样。几本是平级的，换来换去不算往里走，返回键直接离开图鉴。 */
function CodexNav({ codex }: { codex: Codex }) {
  const { book, zh, hits } = codex;
  const nav = useRef<HTMLElement>(null);
  // 用键盘换过来的，焦点还停在这一排上，接着就能换下一本。
  useEffect(() => {
    if (byKeyboard) nav.current?.querySelector<HTMLElement>('[aria-current]')?.focus({ preventScroll: true });
    byKeyboard = false;
  }, []);
  return (
    <nav ref={nav} className="xs-codex-nav" aria-label={zh ? '图鉴' : 'Codex'}>
      {BOOKS.map(({ id, parts, ...name }) => {
        const label = zh ? name.zh : name.en;
        const current = id === book;
        const count = hits && sum(hits, parts);
        return (
          <Link
            key={id}
            replace
            className={`xs-nav-item${current ? ' is-current' : ''}`}
            to={`/player/${id}`}
            state={{ xsBook: true } satisfies Arrival}
            aria-current={current ? 'page' : undefined}
            onClick={(event) => {
              if (current) {
                event.preventDefault();
                return;
              }
              byKeyboard = event.detail === 0;
              // 那本里也有就带着搜索过去；没有就打开整本，不让人对着一页空的再去清搜索框。
              if (count) clearFilters(id);
              else kept.delete('query');
            }}
          >
            {current && <span className="xs-dot" aria-hidden="true" />}
            <span className="xs-hold" data-label={label}>
              {label}
            </span>
            {count !== null && <small className="xs-seg-hint">{count}</small>}
          </Link>
        );
      })}
    </nav>
  );
}

export function CodexPage({
  codex,
  title,
  corner,
  mods,
  filters,
  hint,
  count,
  view,
  side,
  onEnter,
  children,
}: {
  codex: Codex;
  title: string;
  /** 标题右边的一小块。 */
  corner?: ReactNode;
  mods?: ReactNode;
  filters: ReactNode;
  /** 搜索框里的提示，写清能搜什么。 */
  hint: string;
  count: string;
  /** 现在筛选成了什么样。它一变，就从第一条看起。 */
  view: string;
  /** 右边的详情。 */
  side?: ReactNode;
  /** 在搜索框里按回车或向下键：进到格子里。 */
  onEnter: (key: string) => void;
  children: ReactNode;
}) {
  const { zh, sibling, query, setQuery } = codex;
  const input = useRef<HTMLInputElement>(null);
  const bar = useRef<HTMLDivElement>(null);
  const body = useRef<HTMLDivElement>(null);

  // 按 Ctrl+F 或 / 直接到搜索框，和模组页一样。
  useEffect(() => {
    const onKeyDown = (event: globalThis.KeyboardEvent) => {
      const find = (event.ctrlKey || event.metaKey) && !event.altKey && event.key.toLowerCase() === 'f';
      const slash = event.key === '/' && !event.ctrlKey && !event.metaKey && !event.altKey && !isTyping(event.target);
      if ((!find && !slash) || document.querySelector('.xs-dialog-backdrop')) return;
      event.preventDefault();
      input.current?.focus();
      input.current?.select();
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, []);

  // 滚下去以后再改搜索或筛选，从第一条看起。只滚到筛选条刚好贴住顶上：它停在原处，正在打字、正在点的地方不会跑掉。
  // 内容变短，页面会先自己往回滚，所以改之前滚到哪要一直记着；短得滚不了那么远时，把下面垫高。
  const rolled = useRef(0);
  useEffect(() => {
    const page = body.current?.closest<HTMLElement>('.xs-shell-content');
    const onScroll = () => {
      rolled.current = page?.scrollTop ?? 0;
    };
    page?.addEventListener('scroll', onScroll, { passive: true });
    return () => page?.removeEventListener('scroll', onScroll);
  }, []);
  useLayoutEffect(() => {
    const page = body.current?.closest<HTMLElement>('.xs-shell-content');
    if (!page || !body.current || !bar.current) return;
    const top = page.scrollTop + body.current.getBoundingClientRect().top - page.getBoundingClientRect().top - bar.current.offsetHeight;
    const stuck = rolled.current >= top;
    body.current.style.minHeight = stuck ? `${page.clientHeight - bar.current.offsetHeight}px` : '';
    if (stuck) page.scrollTop = top;
  }, [query, view]);

  return (
    <div className="xs-page xs-codex" data-sibling={sibling || undefined}>
      <header className="xs-codex-title">
        <h1 className="xs-h-page">{title}</h1>
        {corner}
      </header>
      <div className="xs-codex-books">
        <CodexNav codex={codex} />
        {mods}
      </div>
      <div ref={bar} className="xs-codex-bar">
        {filters}
        <SearchBox
          inputRef={input}
          value={query}
          label={hint}
          title={zh ? `${hint}（Ctrl+F）` : `${hint} (Ctrl+F)`}
          hint={hint}
          onChange={setQuery}
          onInto={onEnter}
        />
        <span className="xs-codex-count" role="status">
          {count}
        </span>
      </div>
      <ArtInstallation.Provider value={codex.installationId}>
        <div ref={body} className="xs-codex-body xs-page--pick">
          <div className="xs-page-main">{children}</div>
          {side}
        </div>
      </ArtInstallation.Provider>
    </div>
  );
}

export const isTyping = (target: EventTarget | null) => Boolean((target as HTMLElement | null)?.closest?.('input, textarea, select, [contenteditable="true"]'));

// -- 格子 ----------------------------------------------------------------------

/** 按坐标找旁边的那一格。一行几格由窗口大小决定，所以不按序号算，直接看它们现在画在哪。左右键走到这一行的头就停住。 */
function neighbour(from: HTMLElement, all: HTMLElement[], key: string): HTMLElement | undefined {
  const origin = from.getBoundingClientRect();
  const x = origin.left + origin.width / 2, y = origin.top + origin.height / 2;
  const horizontal = key === 'ArrowLeft' || key === 'ArrowRight';
  const direction = key === 'ArrowLeft' || key === 'ArrowUp' ? -1 : 1;
  // offsetHeight 取过整，屏幕缩放时会少算一点点，正好差半格的就够不到了，所以再按没取整的高放宽一点。
  const limit = horizontal ? Math.max(from.offsetHeight / 2, origin.height / 2 + 1) : Infinity;
  // 图鉴的两种网格都按 DOM 顺序逐行排列、同一行顶边对齐。其他布局仍从头逐项量。
  const ordered = all.every(cell => cell.matches?.('.xs-codex-grid > li > .xs-codex-cell, .xs-codex-rows > li > .xs-codex-row'));
  const start = ordered ? all.indexOf(from) : -1;
  let best = -1;
  let least = Infinity;
  for (const step of [-1, 1]) {
    let rowTop = origin.top;
    for (let i = start + step; i >= 0 && i < all.length; i += step) {
      if (all[i] === from) continue;
      const box = all[i].getBoundingClientRect();
      if (start >= 0 && box.top !== rowTop) {
        // 换行时，向下看新行的顶边，向上看刚经过那行的顶边。
        // 后面的格子至少隔这么远；同分时仍取文档里靠前的那个。
        const gap = step > 0 ? box.top - y : y - rowTop;
        if (horizontal ? gap > limit : step !== direction || gap > least) break;
        rowTop = box.top;
      }
      const ex = box.left + box.width / 2, ey = box.top + box.height / 2;
      const ahead = direction * (horizontal ? ex - x : ey - y);
      const aside = Math.abs(horizontal ? ey - y : ex - x);
      if (ahead < 8 || aside > limit) continue;
      const far = ahead + aside * 3;
      if (far < least || (far === least && i < best)) [best, least] = [i, far];
    }
  }
  return all[best];
}

/**
 * 一面格子只占一个 Tab 位，进去以后用方向键、Home、End 走。
 * onMove 有的话，走到哪格就选中哪格；没有就只移动焦点，回车再打开。
 */
export function useCells(keys: string[], current: string, onMove?: (key: string) => void) {
  const box = useRef<HTMLDivElement>(null);
  const pending = useRef<(() => void) | null>(null);
  useLayoutEffect(() => () => pending.current?.(), []);
  const [at, setAt] = useState('');
  const onFocus = useCallback((event: FocusEvent<HTMLElement>) => setAt(event.currentTarget.dataset.cell ?? ''), []);
  const stop = keys.includes(at) ? at : keys.includes(current) ? current : keys[0];
  const all = () => [...(box.current?.querySelectorAll<HTMLElement>('[data-cell]') ?? [])];
  const find = (key: string) => box.current?.querySelector<HTMLElement>(`[data-cell="${CSS.escape(key)}"]`);
  const go = (cell?: HTMLElement) => {
    if (!cell?.dataset.cell) return;
    cell.focus();
    onMove?.(cell.dataset.cell);
  };
  // 和外壳的滚动恢复一样，等布局时遇到新操作就让开。打开地图等页面时，
  // 点名的列表可能还没挂载；原本已经挂载的列表则不能把定位交给下一面。
  const locate = (key: string, returning: boolean, apply: (cell: HTMLElement) => void) => {
    pending.current?.();
    const owner = box.current;
    const before = document.activeElement;
    const input = ['wheel', 'pointerdown', 'keydown'] as const;
    const stop = () => {
      if (pending.current !== stop) return;
      pending.current = null;
      input.forEach(type => window.removeEventListener(type, stop, true));
      if (returning) window.clearTimeout(id);
      else cancelAnimationFrame(id);
    };
    const run = () => {
      if (pending.current !== stop) return;
      stop();
      if (owner && owner !== box.current) return;
      const active = document.activeElement;
      if (active && active !== before && active !== document.body && !active.matches('.xs-shell-content')) return;
      const cell = find(key);
      if (cell) apply(cell);
    };
    const id = returning ? window.setTimeout(run, 80) : requestAnimationFrame(run);
    pending.current = stop;
    input.forEach(type => window.addEventListener(type, stop, { capture: true, passive: true }));
  };
  return {
    /** 放在这面格子外面的那一层上。 */
    area: {
      ref: box,
      onKeyDown: (event: KeyboardEvent) => {
        const from = event.target as HTMLElement;
        if (!from.dataset.cell || event.ctrlKey || event.altKey || event.metaKey || !/^(Home|End|Arrow)/.test(event.key)) return;
        event.preventDefault();
        const cells = all();
        go(event.key === 'Home' ? cells[0] : event.key === 'End' ? cells[cells.length - 1] : neighbour(from, cells, event.key));
      },
    },
    /** 放在每一格上。 */
    cell: (key: string) => ({ 'data-cell': key, tabIndex: key === stop ? 0 : -1, onFocus }),
    enter: () => go(all()[0]),
    /**
     * 这一格不在眼前就滚过去，放在中间。换页时外壳会先滚回最上面，所以晚一帧。
     * 点名要看它的带上 focus：焦点也放过去，接着从这一格往下走。
     */
    reveal: (key: string, { focus = false } = {}) =>
      locate(key, false, cell => {
        const page = cell.closest('.xs-shell-content')?.getBoundingClientRect();
        if (!page) return;
        const { top, bottom } = cell.getBoundingClientRect();
        if (bottom > page.bottom || top < page.top + parseFloat(getComputedStyle(cell).scrollMarginTop)) cell.scrollIntoView({ block: 'center' });
        if (focus) cell.focus({ preventScroll: true });
      }),
    /** 返回来时，键盘焦点回到刚才那一格；它不在原来滚到的那一屏里，就再滚到它。外壳滚回去要一两帧，等它做完。 */
    comeBack: (key: string) =>
      locate(key, true, cell => {
        cell.focus({ preventScroll: true });
        cell.scrollIntoView({ block: 'nearest' });
      }),
  };
}

/** 一格：图、名字、一行小字。图和名字说的是同一件事，读屏只念名字。 */
export function CodexCell({
  name,
  note,
  needle = '',
  shape,
  children,
  ...button
}: ButtonHTMLAttributes<HTMLButtonElement> & { name: string; note?: ReactNode; needle?: string; shape?: 'tall' | 'map' }) {
  return (
    <button type="button" className="xs-codex-cell" {...button}>
      <span className={shape ? `xs-codex-thumb xs-codex-thumb--${shape}` : 'xs-codex-thumb'} aria-hidden="true">
        {children}
      </span>
      <span className="xs-codex-name">
        <Found text={name} needle={needle} />
      </span>
      {note && <span className="xs-codex-note">{note}</span>}
    </button>
  );
}

/** 格子窄，只留搜到的那几个字前后的一小段。 */
export function near(text: string, needle: string): string {
  const at = text.toLowerCase().indexOf(needle);
  return at > 5 ? `…${text.slice(at - 4)}` : text;
}

/**
 * 一整面格子。搜索时分两段：名字对上的在前，只在说明里提到的在后；
 * 混在一起时，搜“标记”会先看到一串名字里没有“标记”的。
 */
export function CodexWall<T extends { id: number }>({
  rows,
  hits,
  label,
  mentioned,
  className,
  children,
}: {
  /** ranked 排好的。 */
  rows: T[];
  hits?: Map<number, string>;
  label: string;
  /** 第二段的标题，例如“技能中提到”。 */
  mentioned: string;
  className: string;
  /** 画一格。line 是提到它的那句说明。 */
  children: (row: T, line: string) => ReactNode;
}) {
  const line = (row: T) => hits?.get(row.id) ?? '';
  const others = hits ? rows.filter(line) : [];
  const list = (part: T[], name: string) => (
    <ul className={className} aria-label={name}>
      {part.map((row) => (
        <li key={row.id}>{children(row, line(row))}</li>
      ))}
    </ul>
  );
  return (
    <>
      {rows.length > others.length && list(others.length ? rows.filter((row) => !line(row)) : rows, label)}
      {others.length > 0 && (
        <section className="xs-codex-group">
          <h2>
            {mentioned}
            <span>{others.length}</span>
          </h2>
          {list(others, mentioned)}
        </section>
      )}
    </>
  );
}

/** 一条都没有时：被筛选挡住了就放开，别的图鉴里有就指过去，都没有就清掉重来。 */
export function CodexNothing({
  codex,
  what,
  behind,
  onReset,
}: {
  codex: Codex;
  what: string;
  /** 被筛选挡住的有几条。只算点了 onReset 以后看得到的，按钮上写几个就看到几个。 */
  behind: number;
  onReset: () => void;
}) {
  const { book, zh, query, setQuery, hits } = codex;
  const said = query.trim();
  const elsewhere = hits ? BOOKS.filter((one) => one.id !== book && sum(hits, one.parts) > 0) : [];
  const button = 'xs-btn xs-btn--outline';
  let text: string;
  let action: ReactNode;
  if (!hits || behind > 0) {
    text = hits
      ? zh ? `当前筛选中没有“${said}”。` : `Nothing in this filter matches “${said}”.`
      : zh ? `没有符合条件的${what}。` : `No ${what} fit this filter.`;
    action = (
      <button type="button" className={button} onClick={onReset}>
        {hits ? (zh ? `查看全部 ${behind} 个结果` : `Show all ${behind}`) : zh ? '清除筛选' : 'Clear the filter'}
      </button>
    );
  } else if (elsewhere.length) {
    text = zh ? `${what}中没有“${said}”。` : `No ${what} match “${said}”.`;
    action = elsewhere.map((one) => (
      <Link key={one.id} replace to={`/player/${one.id}`} state={{ xsBook: true } satisfies Arrival} className={button} onClick={() => clearFilters(one.id)}>
        {zh ? `${one.zh}中有 ${sum(hits, one.parts)} 个` : `${sum(hits, one.parts)} in ${one.en}`}
      </Link>
    ));
  } else {
    text = zh ? `四本图鉴中都没有“${said}”。` : `Nothing in the codex matches “${said}”.`;
    action = (
      <button type="button" className={button} onClick={() => setQuery('')}>
        {zh ? '清除搜索' : 'Clear the search'}
      </button>
    );
  }
  return (
    <div className="xs-codex-nothing">
      <p>{text}</p>
      <div className="xs-look-actions">{action}</div>
    </div>
  );
}

// -- 右边的详情 -----------------------------------------------------------------

/** 右边那一栏：选中的那一条。停在视野里，自己太长时单独滚；换了一条就从头看起。 */
export function CodexSide({ id, label, children }: { id: string; label: string; children: ReactNode }) {
  const side = useRef<HTMLElement>(null);
  useEffect(() => {
    side.current?.scrollTo(0, 0);
  }, [id]);
  return (
    <aside ref={side} className="xs-page-side xs-codex-side" aria-label={label}>
      <ArtInSide.Provider value={true}>{children}</ArtInSide.Provider>
    </aside>
  );
}
