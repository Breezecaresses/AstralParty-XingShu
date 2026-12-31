import { createContext, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import { invoke } from '@tauri-apps/api/core';
import { listen } from '@tauri-apps/api/event';
import { api, type DroppedModRecord, type WorkshopInstallResult, type WorkshopLocalItemState } from '../../shared/api/tauri';
import officialModules from '../../shared/launcherModules.json';
import { isTauriRuntime } from '../../shared/runtime';
import { sameSnapshot } from '../../shared/serialRefresh';
import { counted } from './counted';
import { useWindowReturn } from './useWindowReturn';
import { detectWorkshopModUpdate, isHostedVariant, uniqueWorkshopTargets } from '../../shared/workshopUpdate';
import {
  fetchWorkshopModDetail,
  fetchWorkshopMods,
  readCachedWorkshopMods,
  reportOfficialModulesInstalled,
  reportWorkshopDownloadComplete,
  type WorkshopModItem,
  type WorkshopVersionEntry,
} from '../../shared/workshopClient';
import { type ConflictInspectReport, type LauncherDiskState, errorMessage } from '../../pages/launcher/launcherModel';
import { adaptationText, errorCode, errorText, isCoreConflict, withoutTempId } from './errorText';
import { fileNames, keptFor, type Loader, loadersToAsk, type OtherLoaders, rememberKept } from './otherLoaders';
import { canInstall, installDetail, type InstallBytes, needsPlugin, pausedAfter, pausedModules, pausedNote, pausedRest, pausedUntil, pluginIssueKind, removedText } from './pluginIssue';
import { getLauncherModuleMeta, normalizeModuleSlug, type ModSubGroup } from '../../pages/launcher/launcherModMeta';
import {
  MAX_PRESETS,
  MAX_PRESET_NAME,
  capturePreset,
  carryPresets,
  presetChanges,
  presetCurrentKey,
  presetStorageKey,
  readCurrentPresetName,
  readPresets,
  resolveCurrentPreset,
  type PresetChange,
  type PresetItem,
  type StoredPreset,
} from '../../pages/launcher/modPresets';
import { carrySeen } from './gameNews';
import { useLaunch } from './launchController';

/**
 * 模组的数据和操作，主页、启动栏、模组页共用这一份。
 * 把三种来源（星枢官方模组、工坊模组、从文件导入的模组）合成一张清单，
 * 对外只有“开 / 关 / 安装 / 卸载”这几个动作，页面不需要知道背后走的是哪条接口。
 */

/** 已经下线、不再显示的旧官方模组，和它们当时的名字：安装记录里还会提到。作者再下线别的，在这里补上。 */
export const RETIRED = new Map([
  ['custom-lobby-bg', '自定义大厅背景'],
  ['monster-action', '怪物行动可视'],
  ['auto-social', '自动化社交'],
  ['monster-targeting', '怪物索敌'],
  ['monster-cooldown', '怪物冷却'],
  ['monster-skill-cd', ''],
  ['thinking-time', '思考时间'],
  ['battle-card-points', '战斗卡牌点数'],
  ['quick-thanks', '快捷致谢'],
  ['avatar-praise', '头像点赞'],
  ['star-coin-shop', '每日星币商店'],
  ['settlement-capture', '结算截图'],
]);

/**
 * 星枢插件认得哪些官方模组，是编译时写死的；清单却跟着线上变。
 * 所以插件是最新版时，记下这一版认得哪些。以后它落后了，清单里多出来的就是要先更新插件才会生效的。
 */
const PLUGIN_MODS = 'xingshu.launcher.pluginMods.v1';

function pluginModsAt(version: string): string[] | null {
  try {
    const known = (JSON.parse(localStorage.getItem(PLUGIN_MODS) || '{}') as Record<string, unknown>)[version];
    return Array.isArray(known) ? (known as string[]) : null;
  } catch {
    return null;
  }
}

function rememberPluginMods(version: string, ids: string[]) {
  if (pluginModsAt(version)?.join() === ids.join()) return;
  try {
    const others = Object.entries(JSON.parse(localStorage.getItem(PLUGIN_MODS) || '{}') as Record<string, unknown>).filter(([key]) => key !== version);
    localStorage.setItem(PLUGIN_MODS, JSON.stringify(Object.fromEntries([...others.slice(-3), [version, ids]])));
  } catch {
    // 记不下来，只是以后说不出是哪几个。
  }
}

const NATIVE_ART_ID = 'xingshu.launcher.original-artwork';

/** 装进这两个文件夹的图片和动态立绘，只有星枢插件会读。 */
const PLUGIN_FOLDERS = /^(modimg|xingshu_dynamic_cards)[\\/]/i;
function readByPlugin(paths: string[] | undefined) {
  if (!paths) return false;
  for (const path of paths) if (PLUGIN_FOLDERS.test(path)) return true;
  return false;
}

// 本机每次返回一份新的只读快照。计数和插件判定共用文件名枚举，不持有路径数组。
const FILE_BUDGET = 256;
const fileSummaries = new WeakMap<Record<string, string>, { comparable: number; viaPlugin: boolean }>();
function installedFiles(hashes: Record<string, string>) {
  const saved = fileSummaries.get(hashes);
  if (saved) return saved;
  const paths = Object.keys(hashes);
  const comparable = paths.length <= FILE_BUDGET && uniqueWorkshopTargets(paths) ? paths.length : Infinity;
  const info = { comparable, viaPlugin: readByPlugin(paths) };
  fileSummaries.set(hashes, info);
  return info;
}

type ModRow = {
  id: string;
  name: string;
  description: string;
  installed: boolean;
  disabled?: boolean;
  managed: boolean;
  available: boolean;
  minRuntimeVersion?: string | null;
  requiresRuntimeUpdate?: boolean;
};
type ModCatalog = { modules: ModRow[]; ready: boolean };

type NativeArtState = {
  platform: string;
  mode: string;
  supported: boolean;
  enabled: boolean;
  fileExists: boolean;
  filePath: string;
  requiresCore: boolean;
  nativeDefaultUncensored: boolean;
};

export type ModSource = 'official' | 'community' | 'local';
export type ModGroup = ModSubGroup | 'community';

export interface ModItem {
  key: string;
  id: string;
  name: string;
  author: string;
  brief: string;
  source: ModSource;
  group: ModGroup;
  /** 工坊里的大类（功能优化、卡牌替换…），只有工坊模组才有意义。一个模组可以同时归在几类里。 */
  category: string;
  categoryLabel?: string;
  secondaryCategories?: string[];
  containsCode: boolean;
  version: string;
  installedVersion?: string;
  /** 这个模组在不在“我的模组”里：官方模组都算，社区模组要装过才算。 */
  mine: boolean;
  enabled: boolean;
  canSwitch: boolean;
  canRemove: boolean;
  canInstall: boolean;
  hasUpdate: boolean;
  updateVersionId?: string;
  updateVersionSha256?: string;
  installedVersionId?: string;
  needsVersionChoice?: boolean;
  /** 游戏更新后资源清单变了，这个模组要重新检查、重新装才能用。为空就是不用。 */
  adaptation?: string;
  /** 要装了星枢插件，游戏里才生效。启用了这样的模组，启动游戏时会自动装上插件。 */
  needsCore: boolean;
  /** 靠星枢插件生效的都算：needsCore 的，还有装进插件文件夹的图片。后一种启动时不会为它自动装插件，这里只用来说清楚生不生效。 */
  viaPlugin(): boolean;
  /** 装着的星枢插件是旧的，还不认识这个新增的官方模组：更新插件以后才会生效。 */
  needsNewerPlugin?: boolean;
  /** 当前的游戏版本用不了这个官方模组，自动适配插件时把它停下了。启用着也不生效，要等插件更新。 */
  paused?: boolean;
  /** 能不能在游戏里的悬浮球调设置。 */
  hasInGameSettings: boolean;
  workshopId?: string;
  /** 工坊网址里的名字。网页上“复制 ID”复制的就是它，所以搜索也认。 */
  slug?: string;
  tags?: string[];
  /** 支持哪些渠道。 */
  platforms?: string[];
  /** 工坊里有、在这里却装不了：不支持当前的渠道，或者作者没有把文件传到工坊。 */
  cannot?: 'channel' | 'external';
  downloads?: number;
  /** 安装包多大，字节。工坊没写时是 0。 */
  sizeBytes?: number;
  officialMod?: ModRow;
  localState?: WorkshopLocalItemState;
  droppedRecord?: DroppedModRecord;
  native?: boolean;
}

/** 正在处理的、或者提示里说的是星枢插件本身，不是哪个模组。 */
export const CORE_KEY = 'core';
/** 正在停用或恢复其他插件的加载文件。 */
export const LOADERS_KEY = 'loaders';
/** 正在把官方模组全部启用或停用。 */
export const BATCH_KEY = 'batch';

export interface ModsNotice {
  kind: 'ok' | 'error' | 'info';
  text: string;
  /** 这条提示对应的补救动作，比如“跳过冲突文件继续安装”。 */
  action?: { label: string; run: () => void };
  /** 涉及的文件，一行一个，能打开所在位置的带 open。检查冲突时用。不写是谁家的：后端是照文件名猜的。 */
  files?: Array<{ path: string; open?: () => void }>;
  /** 说的是哪个模组（星枢插件本身的 key 是 CORE_KEY）。装到一半时可能已经转到另一个模组的介绍页，靠它说清楚这条提示是谁的。 */
  about?: { key: string; name: string };
  /** 说的是更新模组的结果。主页的更新是在左边的待办里点的，结果也显示在那里。 */
  update?: boolean;
  /** 说的是停用、恢复其他插件（loaders）或启用全部官方模组（batch）的结果，主页上也显示在左边。 */
  start?: 'loaders' | 'batch';
  /** 开关自己已经翻过去了，这句只念给读屏软件听。显示出来会把下面的清单推走，接着点就点到别的模组上。 */
  quiet?: boolean;
  /** 主页棋盘下面只有一两行的位置，用这句短的。哪些模组变了，棋盘上看得到。 */
  short?: string;
}

export interface ModsController {
  zh: boolean;
  /** 本机的数据读到了没有。没选游戏位置时一直是 false。 */
  ready: boolean;
  /** 官方模组的清单读到了。ready 在读取失败时也是 true。 */
  listed: boolean;
  loading: boolean;
  items: ModItem[];
  mine: ModItem[];
  workshop: ModItem[];
  workshopLoading: boolean;
  workshopError: string;
  /** 工坊清单还是上次打开时存在本机的那份。只拿它把页面画出来，不照它安装，也不照它说有没有新版本。 */
  workshopStale: boolean;
  /** 工坊没连上时，再读一次。 */
  retryWorkshop: () => void;
  enabledCount: number;
  updatableCount: number;
  /** 游戏更新后要重新适配的模组有几个。 */
  adaptCount: number;
  /** 有打开的模组需要星枢插件，但插件还没装。 */
  enabledNeedCore: boolean;
  /** 有打开的模组要靠星枢插件，不管插件现在装没装。 */
  usesCore: boolean;
  /** 已启用、但因为星枢插件装不上或有冲突文件而不会生效的有几个。原因见 launch.blocker。 */
  blockedCount: number;
  /** 已启用、但要等更新星枢插件才会生效的有几个。 */
  lateCount: number;
  /** 已启用、但在当前的游戏版本上暂停使用的有几个。 */
  pausedCount: number;
  /** 更新星枢插件以后多出来的模组。插件不用更新时是空的；不知道多了哪几个时是 null。 */
  newInPlugin: string[] | null;
  pendingKey: string;
  /** 正在安装或更新星枢插件。卸载它、检查冲突文件时 pendingKey 也是 CORE_KEY，那时不能写“更新中”。 */
  installingCore: boolean;
  /** 正在处理的只是开关。这时别的开关照样能点，点了排队。 */
  switching: boolean;
  /** 正在安装、更新或卸载：游戏文件改到一半，不能启动游戏。切开关、换方案很快，不算。 */
  changingFiles: boolean;
  /** 点过“启动游戏”，还差一步没做完（见 startGame），做完就启动。 */
  launchQueued: boolean;
  /** needsPlugin：不管启用了哪些模组，都要带上星枢插件启动（开房、同步对战记录要靠它）。 */
  startGame: (needsPlugin?: boolean) => void;
  /** 正在应用的方案；name 是空的，表示正在恢复到之前的开关。这段时间里开关只切了一半，不能拿去和方案比。 */
  applying: { name: string; done: number; total: number } | null;
  progress: { percent: number; detail: string } | null;
  notice: ModsNotice | null;
  clearNotice: () => void;
  /** 等用户确认的“含代码模组”安装。 */
  codeConfirm: ModItem | null;
  confirmCodeInstall: () => void;
  cancelCodeInstall: () => void;
  toggle: (item: ModItem) => Promise<void>;
  install: (item: ModItem, file?: WorkshopVersionEntry) => Promise<void>;
  /** 有新版本的模组逐个更新，最后一起说结果。 */
  updateAll: () => Promise<void>;
  remove: (item: ModItem) => Promise<void>;
  enableAllOfficial: () => Promise<void>;
  /** 游戏文件夹里其他插件的加载文件。没读到时是 null。 */
  loaders: OtherLoaders | null;
  /** 其中玩家还没有说过要保留的。 */
  loadersToAsk: Loader[];
  /** 停用其他插件的加载文件（移到备份文件夹），或者恢复。 */
  moveLoaders: (list: Loader[], restore: boolean) => Promise<void>;
  /** 保留它们，以后不再提示。换了一份文件会再问。 */
  keepLoaders: () => void;
  disableAllOfficial: () => Promise<void>;
  /** 返回装上了没有。 */
  installCore: (replaceConflicts?: boolean) => Promise<boolean>;
  /** 插件要用的文件被改过时，先看清是哪些文件。 */
  inspectCore: () => Promise<void>;
  uninstallCore: () => Promise<void>;
  openFolder: () => void;
  reload: () => void;
  /**
   * 介绍页刚读到一个模组时交过来。清单可能是几小时前读的，之后上架的模组、出的新版本都不在里面，
   * 所以以刚读到的这份为准：该能安装的能安装，该有“更新”的有“更新”。
   */
  noteDetail: (detail: WorkshopModItem) => void;
  presets: StoredPreset[];
  /** 方案管的那些开关现在各是开是关。原版立绘不在里面。 */
  presetItems: PresetItem[];
  /** 现在用的方案。开关被改过也还是它，改了哪些看 presetDrift。 */
  currentPreset: StoredPreset | null;
  /** 现在的开关和 currentPreset 差在哪（enabled 是方案里记的样子）。空的就是没改过。 */
  presetDrift: PresetChange[];
  /** 现在用的方案的名字，只有一处没改过时才有值。 */
  activePreset: string;
  canSavePreset: boolean;
  /** 把当前开关保存为新方案。出问题时返回一句原因，成功返回空串。 */
  savePreset: (name: string) => string;
  /** 用当前开关覆盖一个已有的方案。 */
  updatePreset: (name: string) => void;
  renamePreset: (name: string, next: string) => string;
  deletePreset: (name: string) => void;
  applyPreset: (preset: StoredPreset) => Promise<void>;
}

const WORKSHOP_CACHE_TTL_MS = 60_000;
/** A removed package might have only older or differently styled alternatives. */
export function versionChoicePrompt(updates: ModItem[], zh: boolean) {
  const count = updates.filter((item) => item.needsVersionChoice).length;
  if (!count) return null;
  const ready = updates.length - count;
  const title = ready
    ? zh ? `${ready} 个模组可更新，另有 ${count} 个需选择版本`
      : `${counted(ready, 'update')} available. Choose versions for ${counted(count, 'other mod')}`
    : count === 1
      ? zh ? `请为“${updates[0].name}”选择版本` : `Choose a version of “${updates[0].name}”`
      : zh ? `${count} 个模组需选择版本` : `Choose versions for ${count} mods`;
  return { title, action: ready ? (zh ? '更新可用项' : 'Update available') : zh ? '选择版本' : 'Choose version' };
}

/** 工坊清单放多久算旧。星枢常常一直开着，旧了就在换页、回到窗口时悄悄重读，不然看不到新上架的和新版本。 */
const WORKSHOP_STALE_MS = 10 * 60_000;
let cachedWorkshop: WorkshopModItem[] | null = null;
let cachedWorkshopAt = 0;
let askedWorkshopAt = 0;

function useModsState(): ModsController {
  const launch = useLaunch();
  const { zh, target, installationId, hasPlugin } = launch;
  const diskState = launch.disk?.state;

  const [catalog, setCatalog] = useState<ModCatalog>();
  const [loadedFor, setLoadedFor] = useState('');
  const [loading, setLoading] = useState(false);
  const [{ rows: localStates }, setLocalSnapshot] = useState<{
    rows: Record<string, WorkshopLocalItemState>;
    skipCompare: boolean;
  }>({ rows: {}, skipCompare: false });
  const [dropped, setDropped] = useState<DroppedModRecord[]>([]);
  const [nativeArt, setNativeArt] = useState<NativeArtState | null>(null);
  const [loaders, setLoaders] = useState<OtherLoaders | null>(null);
  const [keptLoaders, setKeptLoaders] = useState<string[]>([]);
  // 这次打开还没读过工坊时，先用上次存在本机的那份，免得页面空着等。
  const [workshopItems, setWorkshopItems] = useState<WorkshopModItem[]>(() => cachedWorkshop ?? readCachedWorkshopMods()?.items ?? []);
  const [workshopFresh, setWorkshopFresh] = useState(() => Boolean(cachedWorkshop));
  const [detailed, setDetailed] = useState<ReadonlyMap<string, WorkshopModItem>>(() => new Map());
  const [workshopLoading, setWorkshopLoading] = useState(() => !cachedWorkshop);
  const [workshopError, setWorkshopError] = useState('');
  const [revision, setRevision] = useState(0);
  const [remoteRevision, setRemoteRevision] = useState(0);
  const [pendingKey, setPendingKey] = useState('');
  const [installingCore, setInstallingCore] = useState(false);
  const [progress, setProgress] = useState<{ percent: number; detail: string; opening?: string } | null>(null);
  const [notice, setNotice] = useState<ModsNotice | null>(null);
  const [codeConfirm, setCodeConfirm] = useState<ModItem | null>(null);
  const [launchQueued, setLaunchQueued] = useState(false);
  const noticeWhenQueued = useRef<ModsNotice | null>(null);
  const [presets, setPresets] = useState<StoredPreset[]>([]);
  const [presetName, setPresetName] = useState('');
  const busy = useRef(false);
  /** 正在做的事是这里自己发起的：做完由发起的那段代码收尾，不听后端说“这一个装完了”就提前放开。 */
  const own = useRef(false);
  /** 一次处理好几个时，进度按总数算，文字也由这里写：后端只知道手上这一个。counted 是总数由后端数的，from 是开头装星枢插件占掉的百分之几。 */
  const batch = useRef<{ index: number; total: number; counted?: boolean; from?: number; text: (index: number, total: number) => string } | null>(null);

  // -- 点下开关马上翻过去 ---------------------------------------------------
  // 开关真正的状态要把游戏文件夹重读一遍才知道，慢的时候要等一两秒。所以先照玩家点的显示，读到以后以读到的为准，没切成的翻回来。
  // turn 是第几次点。landed 是已经切好的到第几次为止：在它之后才开始的那次重读，读到的才是切好以后的样子。
  // switched 是切好了、还没重读到的，再点同一个开关时按它算，不按清单里的旧样子算。
  const [wished, setWished] = useState<ReadonlyMap<string, { on: boolean; turn: number }>>(() => new Map());
  const wishedNow = useRef(wished);
  const turn = useRef(0);
  const landed = useRef(0);
  const switched = useRef(new Map<string, { on: boolean; turn: number }>());
  /** 重读到第几次为止了。switched 里的等新清单摆上来才清，见 foundNow。 */
  const settledTurn = useRef(0);
  const [switching, setSwitching] = useState(false);
  const [applying, setApplying] = useState<ModsController['applying']>(null);
  const draining = useRef(false);
  const switchQueue = useRef<Array<{ item: ModItem; on: boolean; turn: number; hush: boolean }>>([]);
  const putWished = (next: ReadonlyMap<string, { on: boolean; turn: number }>) => {
    wishedNow.current = next;
    setWished(next);
  };
  const wish = (key: string, on: boolean) => {
    turn.current += 1;
    putWished(new Map(wishedNow.current).set(key, { on, turn: turn.current }));
    return turn.current;
  };
  const land = (key: string, on: boolean, at: number) => {
    switched.current.set(key, { on, turn: at });
    landed.current = at;
  };
  /** 没切成的那一个翻回来。点过之后又点了的不管，后一次说了算。 */
  const unwish = (key: string, at: number) => {
    if (wishedNow.current.get(key)?.turn === at) putWished(new Map([...wishedNow.current].filter(([entry]) => entry !== key)));
  };
  /** 重读完了，到 upTo 为止切好的都以读到的为准。 */
  const settle = (upTo: number) => {
    const left = [...wishedNow.current].filter(([, value]) => value.turn > upTo);
    if (left.length !== wishedNow.current.size) putWished(new Map(left));
    settledTurn.current = Math.min(upTo, turn.current);
  };

  const ready = Boolean(installationId) && loadedFor === installationId;
  /** 只重读本机（游戏文件夹里现在有什么），不去打扰工坊服务器。没读成就保持原样，不报错。 */
  const quiet = useRef(false);
  const shownFor = useRef('');
  const asked = useRef(0);
  const readers = useRef<Array<{ at: number; done: () => void }>>([]);
  const readAgain = () => {
    asked.current += 1;
    setRevision(asked.current);
  };
  const refreshLocal = () => {
    quiet.current = true;
    readAgain();
  };
  /** 这一次重读工坊是星枢自己要读的：没读成就继续用手上那份，不报错。 */
  const workshopQuiet = useRef(false);
  const refreshStaleWorkshop = () => {
    if (busy.current || !cachedWorkshop || Date.now() - Math.max(cachedWorkshopAt, askedWorkshopAt) < WORKSHOP_STALE_MS) return;
    workshopQuiet.current = true;
    setRemoteRevision((value) => value + 1);
  };
  const retryWorkshop = () => {
    workshopQuiet.current = false;
    setWorkshopError('');
    setWorkshopLoading(true);
    setRemoteRevision((value) => value + 1);
  };
  /** 本机和工坊清单都重读。 */
  const reload = () => {
    quiet.current = false;
    readAgain();
    setRemoteRevision((value) => value + 1);
  };
  /**
   * 重读，并且等本机这一遍读完。装好、更新、卸载以后先等这一步，再说结果、放开按钮：
   * 不等的话，清单有一两秒还是旧样子，刚装好的那一行又写着“安装”，提示里的“撤销”也会拿旧清单去比，什么都撤销不了。
   * 游戏文件夹读得很慢时最多等 4 秒。
   */
  const reloaded = () =>
    new Promise<void>((resolve) => {
      const timer = window.setTimeout(resolve, 4000);
      readers.current.push({
        at: asked.current + 1,
        done: () => {
          window.clearTimeout(timer);
          resolve();
        },
      });
      refreshLocal();
      setRemoteRevision((value) => value + 1);
    });

  // -- 读本机的模组状态 ----------------------------------------------------
  const diskReads = useRef(new Map<string, Promise<unknown>>());
  useEffect(() => {
    if (!isTauriRuntime()) return;
    let active = true;
    const wasQuiet = quiet.current;
    quiet.current = false;
    const settled = landed.current;
    setLoading(true);
    const read = async () => {
      // 本机要逐文件核验，已开始的读取不能撤销。同目录等上一轮结束，只有最新的请求再查一遍。
      // 不能直接用上一轮结果，等待期间可能已经切换、更新或卸载了模组。
      const disk = diskReads.current;
      await disk.get(installationId);
      if (!active) return;
      const job = Promise.allSettled([
        invoke<ModCatalog>('launcher_mods', { installationId: installationId || null }),
        installationId ? api.workshopListLocalState(installationId) : Promise.resolve([] as WorkshopLocalItemState[]),
        installationId ? api.listDroppedMods(installationId) : Promise.resolve([] as DroppedModRecord[]),
        invoke<NativeArtState>('launcher_get_native_anti_censor', {
          installationId: installationId || null,
          platform: target.channel || null,
        }),
        installationId ? invoke<OtherLoaders>('launcher_other_loaders', { installationId }) : Promise.resolve(null),
      ]);
      disk.set(installationId, job);
      const [modCat, localList, droppedList, art, others] = await job;
      disk.delete(installationId);
      if (!active) return;
      // 自动重读（换页、回到窗口）时某一项没读成，就留着上一次读到的，不清空也不报错。
      const keep = wasQuiet && shownFor.current === installationId;
      // 每次仍查磁盘。只在同目录静默复查时沿用完全相同的结果，开关结算留给 foundNow。
      let budget = FILE_BUDGET;
      if (droppedList.status === 'fulfilled') {
        for (const row of droppedList.value) {
          budget -= row.targets?.length ?? 0;
          if (budget < 0) break;
        }
      }
      const reuse = keep && !switched.current.size && !wishedNow.current.size && budget >= 0;
      function fewFiles(old: Record<string, WorkshopLocalItemState>) {
        // 小记录只统计一次。大记录、路径重名或无需看路径的插件直接接收新结果。
        let remaining = budget;
        for (const row of Object.values(old)) {
          if (!row.installedFileHashes) continue;
          if (row.usesModimg || row.installKind === 'plugin_mod' || row.installKind === 'xspkg') return false;
          remaining -= installedFiles(row.installedFileHashes).comparable;
          if (remaining < 0) return false;
        }
        return true;
      }
      function current<T>(before: T, next: T) {
        return reuse && sameSnapshot(before, next) ? before : next;
      }
      if (modCat.status === 'fulfilled') setCatalog((old) => current(old, modCat.value));
      else if (!keep) setCatalog(undefined);
      if (localList.status === 'fulfilled') {
        // 同一个模组既有工坊记录又有本地库记录时，以工坊记录为准。
        const next: Record<string, WorkshopLocalItemState> = Object.create(null);
        for (const entry of localList.value) if (entry.canRestore && entry.source === 'library') next[entry.modId] = entry;
        for (const entry of localList.value) if (entry.canRestore && entry.source !== 'library') next[entry.modId] = entry;
        // 同一批静默复查只探测一次大清单，此后整份接收，不反复扫文件名。
        // 切目录、手动刷新、开关结算或条目顺序变化后重新评估。
        setLocalSnapshot((previous) => {
          if (!reuse || !sameSnapshot(Object.keys(previous.rows), Object.keys(next))) return { rows: next, skipCompare: false };
          if (previous.skipCompare || !fewFiles(previous.rows)) return { rows: next, skipCompare: true };
          return sameSnapshot(previous.rows, next) ? previous : { rows: next, skipCompare: false };
        });
      } else if (!keep) setLocalSnapshot({ rows: {}, skipCompare: false });
      if (droppedList.status === 'fulfilled') setDropped((old) => current(old, droppedList.value));
      else if (!keep) setDropped([]);
      if (art.status === 'fulfilled') setNativeArt((old) => current(old, art.value));
      // 只是多一条提醒，没读成不报错。
      if (others.status === 'fulfilled') setLoaders((old) => current(old, others.value));
      else if (!keep) setLoaders(null);
      setKeptLoaders((old) => current(old, keptFor(installationId)));
      shownFor.current = installationId;
      setLoadedFor(installationId);
      setLoading(false);
      const failure = [modCat, localList, droppedList].find((result) => result.status === 'rejected');
      if (!failure) settle(settled);
      if (failure?.status === 'rejected' && !keep) setNotice({ kind: 'error', text: errorText(failure.reason, zh) });
      const waiting = readers.current;
      readers.current = waiting.filter((reader) => reader.at > revision);
      for (const reader of waiting) if (reader.at <= revision) reader.done();
    };
    void read();
    return () => {
      active = false;
    };
  }, [installationId, target.channel, revision, diskState]);

  // -- 读工坊清单 ----------------------------------------------------------
  useEffect(() => {
    const wasQuiet = workshopQuiet.current;
    workshopQuiet.current = false;
    if (remoteRevision === 0 && cachedWorkshop && Date.now() - cachedWorkshopAt < WORKSHOP_CACHE_TTL_MS) {
      setWorkshopItems(cachedWorkshop);
      setWorkshopLoading(false);
      return;
    }
    const controller = new AbortController();
    askedWorkshopAt = Date.now();
    if (!cachedWorkshop) setWorkshopLoading(true);
    if (!wasQuiet) setWorkshopError('');
    void fetchWorkshopMods('all', '', controller.signal)
      .then(({ items }) => {
        if (controller.signal.aborted) return;
        const before = new Set((cachedWorkshop ?? []).map((item) => item.id));
        const now = new Set(items.map((item) => item.id));
        cachedWorkshop = items;
        cachedWorkshopAt = Date.now();
        setWorkshopItems(items);
        setWorkshopFresh(true);
        setWorkshopError('');
        // 清单刚读过，以它为准：里面有的用清单那份；原来有、现在没有的是下架了，也不留。
        // 仅凭链接访问的，和刚上架、清单还没跟上的继续留着，介绍页才装得了。
        const keep = (item: WorkshopModItem) => !now.has(item.id) && (item.visibility === 'unlisted' || !before.has(item.id));
        setDetailed((prev) => (prev.size ? new Map([...prev].filter(([, item]) => keep(item))) : prev));
      })
      .catch((issue) => {
        if (!controller.signal.aborted && !wasQuiet) setWorkshopError(errorMessage(issue));
      })
      .finally(() => {
        if (!controller.signal.aborted) setWorkshopLoading(false);
      });
    return () => controller.abort();
  }, [remoteRevision]);

  // One anonymous, serial detail read per relevant list entry. Local refreshes and React
  // StrictMode must not turn a failed request into a polling loop.
  // 预判要补读哪些版本时已检查过更新。按摘要对象复用，不能拿编号相同的旧判断套在详情上。
  const { variantIds, summaries } = useMemo(() => {
    const summaries = new Map<WorkshopModItem, ReturnType<typeof detectWorkshopModUpdate>>();
    const ids: string[] = [];
    if (ready && workshopFresh) {
      for (const item of workshopItems) {
        const local = localStates[item.id];
        if (!local) continue;
        const update = detectWorkshopModUpdate(local, item, target.channel);
        summaries.set(item, update);
        if (update.needsDetail) ids.push(item.id);
      }
    }
    return { variantIds: ids.join('\n'), summaries };
  }, [ready, workshopFresh, workshopItems, localStates, target.channel]);
  const compared = useRef(new WeakSet<WorkshopModItem>());
  const knownDetails = useRef(detailed);
  knownDetails.current = detailed;
  useEffect(() => {
    if (!variantIds) return;
    const ids = new Set(variantIds.split('\n'));
    const controller = new AbortController();
    const { signal } = controller;
    void (async () => {
      await Promise.resolve();
      for (const summary of workshopItems) {
        if (signal.aborted) return;
        if (compared.current.has(summary) || knownDetails.current.has(summary.id)) continue;
        if (!ids.has(summary.id)) continue;
        try {
          const detail = await fetchWorkshopModDetail(summary.id, undefined, signal);
          if (signal.aborted) return;
          if (detail.id !== summary.id || !detail.downloadable || !detail.versions?.length ||
              detail.visibility === 'private' || (detail.status && detail.status !== 'approved') ||
              detail.sha256 !== summary.sha256 || (detail.versionCount != null && summary.versionCount != null && detail.versionCount !== summary.versionCount)) continue;
          setDetailed((prev) => prev.has(summary.id) ? prev : new Map(prev).set(summary.id, detail));
        } catch {
          // No badge on incomplete information. A fresh catalog or opening the details can retry.
        } finally {
          if (!signal.aborted) compared.current.add(summary);
        }
      }
    })();
    return () => controller.abort();
  }, [variantIds, installationId, target.channel, workshopItems]);

  // -- 别处（悬浮球、拖入安装）改了模组，这里跟着刷新 ----------------------
  useEffect(() => {
    if (!isTauriRuntime()) return;
    let active = true;
    const stops: Array<() => void> = [];
    const keep = (stop: () => void) => {
      if (active) stops.push(stop);
      else stop();
    };
    void listen('xingshu:modules-changed', () => {
      if (active) reload();
    }).then(keep);
    void listen<{ modId: string; stage: string; percent: number; detail: string }>('xingshu:mod-install-progress', ({ payload }) => {
      if (!active || !payload) return;
      if (payload.stage === 'done' || payload.stage === 'error') {
        if (own.current) return;
        busy.current = false;
        setPendingKey('');
        setProgress(null);
        if (payload.stage === 'done') reload();
        return;
      }
      busy.current = true;
      setPendingKey((prev) => prev || payload.modId);
      const many = batch.current;
      const counted = many?.counted ? /\((\d+)\/(\d+)\)/.exec(payload.detail) : null;
      const from = many?.from ?? 0;
      const percent = many && !many.counted ? ((many.index + payload.percent / 100) / many.total) * 100 : from + (payload.percent * (100 - from)) / 100;
      const detail = !many ? payload.detail : counted ? many.text(Number(counted[1]), Number(counted[2])) : many.total ? many.text(many.index + 1, many.total) : '';
      setProgress((prev) => ({ percent: Math.max(prev?.percent ?? 0, percent), detail: detail || prev?.detail || payload.detail }));
    }).then(keep);
    // 装星枢插件报进度用的是另一条消息，不接的话进度条一直停在开头。启动游戏时顺带装的不归这里管。
    void listen<InstallBytes & { stage: string; percent: number }>('xingshu:component-install-progress', ({ payload }) => {
      if (!active || !payload || !own.current || payload.stage === 'done' || payload.stage === 'error') return;
      // 启用全部官方模组时会先装上它，算作前三成，后面的模组接着往上算。
      const many = batch.current;
      if (many) many.from = 30;
      const percent = many ? payload.percent * 0.3 : payload.percent;
      const speaksZh = live.current.zh;
      setProgress((prev) => prev && { ...(many ? prev : installDetail(prev, payload, speaksZh)), percent: Math.max(prev.percent, percent) });
    }).then(keep);
    return () => {
      active = false;
      stops.forEach((stop) => stop());
    };
  }, []);

  // 别的页面（安装记录里撤销、检查问题、还没重做的旧页面）也会改游戏里的文件，
  // 用户还可能在资源管理器或游戏里动过。所以每次换页、每次回到星枢窗口，都把本机状态重读一遍，
  // 不指望每个改动的地方都记得来通知。正在装东西的时候不读，等它装完自己会读。
  const { pathname, search } = useLocation();
  const navigate = useNavigate();
  const firstPath = useRef(true);
  const lastLocalRefreshAt = useRef(0);
  useEffect(() => {
    if (firstPath.current) {
      firstPath.current = false;
      lastLocalRefreshAt.current = Date.now();
      return;
    }
    if (busy.current) return;
    // 回到和模组/安装状态直接相关的页面时立即核对磁盘；切到数据/图鉴/账号页则节流避免反复扫盘卡顿。
    const modRelated = /^\/(dashboard|extensions|mod|maintenance|settings)\b/.test(pathname);
    const now = Date.now();
    if (!modRelated && now - lastLocalRefreshAt.current < 10_000) return;
    lastLocalRefreshAt.current = now;
    refreshLocal();
  }, [pathname]);
  // 从“我的模组”切到“工坊”只换了地址后面的部分，所以这里连它一起看。
  useEffect(refreshStaleWorkshop, [pathname, search]);
  useWindowReturn(() => {
    if (!busy.current) {
      lastLocalRefreshAt.current = Date.now();
      refreshLocal();
    }
    // 上次没连上工坊的，回到窗口时再读一次：多半是网络刚恢复。
    if (workshopError) retryWorkshop();
    else refreshStaleWorkshop();
  });

  // 重新打开启动器时，接上还没下完的安装。
  useEffect(() => {
    if (!isTauriRuntime() || !installationId) return;
    let active = true;
    void api.workshopActiveInstallProgress(installationId).then((prog) => {
      if (!active || !prog) return;
      busy.current = true;
      setPendingKey(prog.modId);
      setProgress({ percent: prog.percent, detail: prog.detail });
    });
    return () => {
      active = false;
    };
  }, [installationId]);

  useEffect(() => {
    setPresets(installationId ? readPresets(installationId) : []);
    setPresetName(installationId ? readCurrentPresetName(installationId) : '');
  }, [installationId]);

  // 换了游戏位置，上一个位置留下的提示和确认就过时了：上面的按钮（跳过冲突、备份后安装、撤销）
  // 动的还是原来那个文件夹。处理途中换不了位置，见 LocationDialog。
  const lastPlace = useRef(installationId);
  useEffect(() => {
    setNotice(null);
    setCodeConfirm(null);
    settle(Infinity);
    // 刚找到游戏（之前是空的）不算换位置：那时点的“启动游戏”要的就是它。
    if (lastPlace.current && lastPlace.current !== installationId) setLaunchQueued(false);
    lastPlace.current = installationId;
  }, [installationId]);

  // 插件装不上的原因没有了（比如游戏自己换回了原版文件），还说着它的旧提示就收掉。
  const coreBlocked = Boolean(launch.diskIssue);
  useEffect(() => {
    if (!coreBlocked) setNotice((prev) => (prev?.kind === 'error' && prev.about?.key === CORE_KEY ? null : prev));
  }, [coreBlocked]);

  // 开始启动时会顺带装上插件，之前说着插件的提示（冲突清单、没装成功、已卸载）就过时了。
  // 又被冲突拦下的话，页面上方会重新写出原因和“检查冲突文件”。
  useEffect(() => {
    if (launch.busy) setNotice((prev) => (prev?.about?.key === CORE_KEY ? null : prev));
  }, [launch.busy]);

  // 游戏更新到了新的文件夹（TapTap 是这样），后端找到以后会说是哪一处，换过去。正在启动、正在动文件时先记着，做完再换。
  const [foundPlace, setFoundPlace] = useState('');
  useEffect(() => {
    if (!isTauriRuntime()) return;
    let active = true;
    let stop: (() => void) | undefined;
    void listen<string>('xingshu:game-version-found', ({ payload }) => {
      if (active && payload) setFoundPlace(payload);
    }).then((fn) => {
      if (active) stop = fn;
      else fn();
    });
    return () => {
      active = false;
      stop?.();
    };
  }, []);
  const holdPlace = launch.busy || launchQueued || Boolean(pendingKey) || switching || Boolean(applying);
  useEffect(() => {
    if (!foundPlace || holdPlace) return;
    setFoundPlace('');
    if (target.channel !== 'TAPTAP') return;
    void target.refresh(true).then(() => {
      // 刷新列表的这一会儿又开始忙了，接着等。
      if (busy.current || live.current.starting) setFoundPlace(foundPlace);
      else {
        carryPresets(installationId, foundPlace);
        carrySeen(installationId, foundPlace);
        target.select(foundPlace);
      }
    });
    // 换语言、换页面都不用重做，只看有没有找到、忙不忙。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [foundPlace, holdPlace]);

  const pluginVersion = launch.installedComponentVersion;
  useEffect(() => {
    if (ready && catalog?.ready && diskState === 'installed' && pluginVersion) rememberPluginMods(pluginVersion, catalog.modules.map((mod) => mod.id));
  }, [catalog, diskState, pluginVersion, ready]);
  const pluginMods = useMemo(
    () => (launch.componentUpdate && pluginVersion ? pluginModsAt(pluginVersion) : null),
    [launch.componentUpdate, pluginVersion],
  );
  const pausedMods = useMemo(() => pausedModules(launch.disk), [launch.disk]);

  // -- 把三种来源合成一张清单 ----------------------------------------------
  const ws = useMemo(() => {
    const byId = new Map<string, WorkshopModItem>();
    for (const item of workshopItems) byId.set(item.id, item);
    for (const item of detailed.values()) byId.set(item.id, item);
    return byId;
  }, [workshopItems, detailed]);
  const found = useMemo<ModItem[]>(() => {
    const states = ready ? localStates : {};
    const linkedDrops = new Set(Object.values(states).map((state) => state.linkedDropId).filter(Boolean));
    const list: ModItem[] = [];
    const official = zh ? '星枢官方' : 'XingShu';

    const base: ModRow[] = (
      ready && catalog?.modules?.length
        ? catalog.modules
        : officialModules.map((mod) => ({ ...mod, installed: false, managed: false, available: false }))
    ).filter((mod) => !RETIRED.has(mod.id));
    const seen = new Set(base.map((mod) => mod.id));
    const modules = [...base];
    // 工坊里有、自带的清单里没有的官方模组。本机清单读到之前先补上，读到以后棋盘就不会突然多一格。
    // 读到以后只认本机清单：那里没有的，后端也不认识，开关一点就报错，所以不列，介绍页会说明。
    for (const item of ready && catalog?.modules?.length ? [] : ws.values()) {
      if (!item.id.startsWith('xingshu.launcher.')) continue;
      const slug = item.id.slice('xingshu.launcher.'.length);
      if (!slug || seen.has(slug) || RETIRED.has(slug) || slug === 'original-artwork') continue;
      seen.add(slug);
      modules.push({
        id: slug,
        name: item.name,
        description: item.description,
        installed: false,
        managed: false,
        available: false,
      });
    }

    for (const mod of modules) {
      if (mod.id === 'original-artwork') continue;
      const id = `xingshu.launcher.${mod.id}`;
      const remote = ws.get(id);
      const local = states[id];
      const installed = mod.installed || Boolean(local?.canRestore);
      const enabled = mod.installed ? !mod.disabled : local?.phase === 'installed';
      const canFlip = ready && (mod.installed || local?.phase === 'installed' || local?.phase === 'disabled');
      const canFirstInstall = ready && !installed && mod.available;
      list.push({
        key: id,
        id,
        name: mod.name,
        author: remote?.author || official,
        // 以本机这份为准：线上那份写的是最新版插件的功能，没更新的人还没有。
        brief: mod.description || remote?.description || '',
        source: 'official',
        group: getLauncherModuleMeta(mod.id).group,
        category: 'optimization',
        containsCode: false,
        version: remote?.version || '',
        mine: true,
        enabled: Boolean(enabled),
        canSwitch: canFlip || canFirstInstall,
        canRemove: false,
        canInstall: false,
        hasUpdate: false,
        needsCore: true,
        viaPlugin: () => true,
        needsNewerPlugin: Boolean(mod.requiresRuntimeUpdate || (pluginMods && !pluginMods.includes(mod.id))),
        paused: pausedMods.includes(mod.id),
        // 暂停的模组不会出现在游戏内的功能中心里。
        hasInGameSettings: !pausedMods.includes(mod.id),
        workshopId: remote ? id : undefined,
        slug: remote?.slug,
        downloads: remote?.downloads,
        officialMod: mod,
        localState: local,
      });
    }

    // 原版立绘：不靠星枢插件，直接改游戏自己的设置，所以单独处理。
    const steam = nativeArt?.mode === 'steam_native' || target.channel.startsWith('STEAM');
    list.push({
      key: NATIVE_ART_ID,
      id: NATIVE_ART_ID,
      name: zh ? '原版立绘' : 'Original artwork',
      author: official,
      brief: steam
        ? zh ? '显示未和谐的原版立绘和卡面，无需星枢插件' : 'Shows the original uncensored artwork. No plugin needed.'
        : zh ? '显示未和谐的原版立绘和卡面，并解锁游戏设置中的“直播模式”开关，无需星枢插件' : 'Shows the original artwork and unlocks the in-game Live Mode switch. No plugin needed.',
      source: 'official',
      group: 'media',
      category: 'optimization',
      containsCode: false,
      version: '',
      mine: true,
      enabled: Boolean(nativeArt?.enabled),
      canSwitch: isTauriRuntime() && Boolean(nativeArt?.supported ?? true) && Boolean(nativeArt),
      canRemove: false,
      canInstall: false,
      hasUpdate: false,
      needsCore: false,
      viaPlugin: () => false,
      hasInGameSettings: false,
      native: true,
    });

    const droppedById = new Map((ready ? dropped : []).map((record) => [record.modId, record]));

    const notInstalled: ReturnType<typeof detectWorkshopModUpdate> = { hasUpdate: false };
    for (const id of new Set([...ws.keys(), ...Object.keys(states)])) {
      if (id.startsWith('xingshu.launcher.') || RETIRED.has(normalizeModuleSlug(id))) continue;
      const remote = ws.get(id);
      const local = states[id];
      const phase = local?.phase;
      const installed = phase === 'installed' || phase === 'disabled' || phase === 'prepared';
      const fromLibrary = local?.source === 'library';
      // 上次存在本机的清单可能过时：说不准有没有新版本，也不能照它安装。
      const current = workshopFresh || detailed.has(id);
      const update = !local ? notInstalled
        : (remote && summaries.get(remote)) ?? detectWorkshopModUpdate(local, current ? remote : undefined, target.channel);
      const targetVersion = update.targetVersionId ? remote?.versions?.find((entry) => entry.id === update.targetVersionId) : undefined;
      const platforms = remote?.platforms ?? [];
      const cannot =
        !ready || !current || !remote
          ? undefined
          : target.channel && platforms.length && !platforms.includes(target.channel)
            ? 'channel'
            : remote.downloadable && remote.downloadUrl?.startsWith('/api/workshop/')
              ? undefined
              : 'external';
      // 工坊那份读不到时（断网、已下架、仅凭链接访问），看本机装的是哪一类。
      const needsCore = Boolean(remote?.containsCode || remote?.installKind === 'xspkg' || local?.installKind === 'xspkg' || local?.installKind === 'plugin_mod');
      // 只在确实要显示插件提示或执行操作时查路径。缓存仅属于这一行的新快照。
      let viaPlugin: boolean | undefined;
      const item: ModItem = {
        key: id,
        id,
        name: remote?.name || local?.name || id,
        author: remote?.author || (fromLibrary ? (zh ? '从文件导入' : 'Imported') : zh ? '社区作者' : 'Community'),
        // 工坊清单还没读到时，不能说它“已不在工坊中”。
        brief:
          remote?.description ||
          (remote
            ? zh ? '作者未填写说明。' : 'The author left no description.'
            : workshopFresh
            ? zh ? '工坊清单中没有此模组，可能已下架，或仅凭链接访问。本机仍保留。' : 'Not in the workshop list: it was taken down, or it is only reachable by link. Your copy stays.'
            : workshopError
              ? zh ? '无法连接工坊，暂时读不到这个模组的说明。' : 'The workshop is unreachable, so its description is not available.'
              : zh ? '正在读取这个模组的说明…' : 'Loading the description…'),
        source: fromLibrary && !remote ? 'local' : 'community',
        group: 'community',
        category: remote?.category || 'optimization',
        categoryLabel: remote?.categoryLabel,
        secondaryCategories: remote?.secondaryCategories,
        containsCode: Boolean(remote?.containsCode || remote?.dllFiles?.length),
        version: targetVersion?.version || remote?.version || remote?.gameVersion || '',
        // 作者换了文件、没改版本号时，不写成“有新版本 1.0.0，当前 1.0.0”。
        installedVersion: update.hasUpdate && update.installedVersion === update.remoteVersion ? undefined : update.installedVersion,
        mine: installed || phase === 'downloaded',
        enabled: phase === 'installed',
        canSwitch: ready && (phase === 'installed' || phase === 'disabled' || (phase === 'downloaded' && Boolean(local?.downloadedPath))),
        canRemove: ready && Boolean(local?.canRestore),
        canInstall: ready && current && !installed && Boolean(remote) && !cannot,
        cannot,
        hasUpdate: update.hasUpdate,
        updateVersionId: update.targetVersionId,
        updateVersionSha256: targetVersion?.sha256,
        installedVersionId: local?.installedVersionId ?? undefined,
        needsVersionChoice: update.needsVersionChoice,
        adaptation: update.needsAdaptation ? adaptationText(update.adaptationReason, zh) : undefined,
        needsCore,
        // 本地贴图库的模组在 Steam 上直接改游戏文件，在其他渠道装成由插件读的图片。
        viaPlugin: () => viaPlugin ??= needsCore || Boolean(local?.usesModimg) || (fromLibrary && !target.channel.startsWith('STEAM_'))
          || Boolean(local?.installedFileHashes && installedFiles(local.installedFileHashes).viaPlugin)
          || Boolean(local?.linkedDropId && readByPlugin(droppedById.get(local.linkedDropId)?.targets)),
        hasInGameSettings: false,
        workshopId: remote ? id : undefined,
        slug: remote?.slug,
        tags: remote?.tags,
        platforms,
        downloads: remote?.downloads,
        sizeBytes: remote?.sizeBytes,
        localState: local,
      };
      list.push(item);
    }

    for (const record of ready ? dropped : []) {
      if (!record.canRestore || linkedDrops.has(record.modId)) continue;
      let viaPlugin: boolean | undefined;
      list.push({
        key: `dropped:${record.modId}`,
        id: record.modId,
        name: withoutTempId(record.name),
        author: zh ? '从文件导入' : 'Imported',
        brief: zh
          ? `从文件导入的模组，修改了 ${Math.max(record.fileCount, (record.targets || []).length)} 个游戏文件，可随时停用或卸载。`
          : `Imported from a file (${counted(record.fileCount, 'game file')}). Can be turned off or restored any time.`,
        source: 'local',
        group: 'community',
        category: record.sourceKind === 'xspkg' ? 'optimization' : 'card',
        containsCode: false,
        version: '',
        mine: true,
        enabled: record.phase === 'installed',
        canSwitch: record.phase === 'installed' || record.phase === 'disabled',
        canRemove: true,
        canInstall: false,
        hasUpdate: false,
        adaptation: record.needsAdaptation && record.phase !== 'restored' ? adaptationText(record.adaptationReason, zh) : undefined,
        needsCore: record.sourceKind === 'xspkg',
        viaPlugin: () => viaPlugin ??= record.sourceKind === 'xspkg' || readByPlugin(record.targets),
        hasInGameSettings: false,
        droppedRecord: record,
      });
    }
    return list;
  }, [catalog?.modules, detailed, dropped, ready, localStates, nativeArt, pausedMods, pluginMods, target.channel, workshopError, workshopFresh, ws, summaries, zh]);

  // 连着点几个时，轮到后面的那一刻清单可能已经重读过：要和最新读到的比，不和点下去那一刻的比。
  const foundNow = useRef(found);
  useEffect(() => {
    foundNow.current = found;
    for (const [key, value] of [...switched.current]) if (value.turn <= settledTurn.current) switched.current.delete(key);
  }, [found]);

  const items = useMemo(
    () => (wished.size ? found.map((item) => (wished.has(item.key) ? { ...item, enabled: Boolean(wished.get(item.key)?.on) } : item)) : found),
    [found, wished],
  );
  const mine = useMemo(() => items.filter((item) => item.mine), [items]);
  // 工坊页列的、数的只算正式清单里的。介绍页单独读来的（清单还没读到时先打开的、仅凭链接访问的）不混进来。
  const workshop = useMemo(() => {
    const listed = new Set(workshopItems.map((item) => item.id));
    return items.filter((item) => item.source === 'community' && item.workshopId && listed.has(item.workshopId));
  }, [items, workshopItems]);
  // 换了游戏位置、还没读完时，手里的还是上一处的。
  const loadersHere = ready ? loaders : null;
  const askedLoaders = useMemo(() => loadersToAsk(loadersHere, keptLoaders), [loadersHere, keptLoaders]);
  const enabledCount = useMemo(() => mine.filter((item) => item.enabled).length, [mine]);
  const updatableCount = useMemo(() => mine.filter((item) => item.hasUpdate).length, [mine]);
  const adaptCount = useMemo(() => mine.filter((item) => item.adaptation).length, [mine]);
  const usesCore = mine.some((item) => item.enabled && item.needsCore);
  const enabledNeedCore = !hasPlugin && usesCore;
  const blockedCount = launch.waitsForPlugin ? mine.filter((item) => item.enabled && item.viaPlugin()).length : 0;
  const lateCount = mine.filter((item) => item.enabled && item.needsNewerPlugin && !item.paused).length;
  const pausedCount = mine.filter((item) => item.enabled && item.paused).length;
  const newInPlugin = useMemo(
    () => (!launch.componentUpdate ? [] : pluginMods ? mine.filter((item) => item.needsNewerPlugin).map((item) => item.name) : null),
    [launch.componentUpdate, mine, pluginMods],
  );

  // -- 启动游戏 --------------------------------------------------------------
  // 点“启动游戏”时还差一步的（在找游戏、在检查、在读模组清单、在切开关、在应用方案），先记下，做完就启动，
  // 不用等按钮能点了再点一次。检查没成功、开关没切成时作废：先让玩家看到出了什么问题。
  const changingFiles = Boolean(pendingKey) && !switching && !applying;
  const checkFailed = launch.action === 'checking' && Boolean(launch.checkProblem) && !launch.rechecking;
  const unsettled =
    !installationId || launch.action === 'checking' || (isTauriRuntime() && !ready) || Boolean(pendingKey) || switching || Boolean(applying);
  const wantsPlugin = useRef(false);
  const startGame = (needsPlugin = false) => {
    if (launch.busy || changingFiles || checkFailed || launch.action === 'running' || !(installationId || target.busy)) return;
    noticeWhenQueued.current = notice;
    wantsPlugin.current = needsPlugin;
    setLaunchQueued(true);
  };
  useEffect(() => {
    if (!launchQueued) return;
    const failed = notice?.kind === 'error' && notice !== noticeWhenQueued.current;
    if (checkFailed || failed || launch.locationOpen || launch.action === 'running' || !(installationId || target.busy)) setLaunchQueued(false);
    else if (!unsettled) {
      setLaunchQueued(false);
      void launch.launch(usesCore || wantsPlugin.current ? 'both' : 'start');
    }
  });

  // 一启动，“下次启动游戏时生效”说的就是这一次了，“撤销”也不能再点：成功的提示到此为止。没做成的留着，原因还要看。
  const going = launch.busy || launch.action === 'running';
  useEffect(() => {
    if (going) setNotice((shown) => (shown?.kind === 'ok' ? null : shown));
  }, [going]);

  // -- 动作 ----------------------------------------------------------------
  const begin = (key: string) => {
    // 装、卸、检查星枢插件只看游戏文件夹，不用等模组清单读完。
    if (!(key === CORE_KEY ? installationId : ready) || busy.current || pendingKey) return false;
    busy.current = true;
    own.current = true;
    setPendingKey(key);
    return true;
  };
  const finish = () => {
    busy.current = false;
    own.current = false;
    batch.current = null;
    setPendingKey('');
    setInstallingCore(false);
    setProgress(null);
  };

  const flip = async (item: ModItem, enabled: boolean) => {
    // 刚下载好、清单还没重读到的官方模组也算装好了，再点就是开关，不是再下载一次。
    if (item.officialMod && (item.officialMod.installed || switched.current.has(item.key))) {
      await invoke('launcher_toggle_mod', { installationId, modId: item.officialMod.id, enabled });
    } else if (item.droppedRecord) {
      await api.toggleDroppedMod(installationId, item.droppedRecord.modId, enabled);
    } else if (item.localState) {
      await api.workshopToggleMod(installationId, item.localState.modId, enabled);
    } else if (item.officialMod && enabled) {
      // 官方模组第一次打开：先下载，下载完就是开着的。
      await invoke('launcher_change_mod', { installationId, modId: item.officialMod.id, install: true });
      void reportOfficialModulesInstalled([item.officialMod.id], 'pc');
    }
  };

  /** 真正去切一个开关，切好后返回一句结果。 */
  const switchOne = async (item: ModItem, next: boolean): Promise<string> => {
    if (item.native) {
      const state = await invoke<NativeArtState>('launcher_set_native_anti_censor', {
        installationId: installationId || null,
        platform: target.channel || null,
        enabled: next,
      });
      setNativeArt(state);
      return state.enabled
        ? zh ? '已启用“原版立绘”，重新进入游戏后生效。' : 'Original artwork is on. Restart the game to see it.'
        : zh ? '已停用“原版立绘”，游戏设置已还原。' : 'Original artwork is off.';
    }
    // 没装星枢插件、启动时又不会自动装上的（比如游戏刚更新，插件还没适配），启用了也要等装好插件。
    const waitsForPlugin = launch.waitsForPlugin && item.viaPlugin();
    // 下载好还没装过的，装进去才知道里面有没有要插件读的图片；插件又装不上时，先不说什么时候生效。
    const unsure = !waitsForPlugin && launch.waitsForPlugin && item.localState?.phase === 'downloaded';
    await flip(item, next);
    return next
      ? waitsForPlugin
        ? zh ? `已启用“${item.name}”，${needsPlugin(launch.blocker, zh)}。` : `${item.name} is on. It ${needsPlugin(launch.blocker, zh)}.`
        : item.paused
        ? zh ? `已启用“${item.name}”。${pausedNote(zh, launch.pausedUntil)}` : `${item.name} is on. ${pausedNote(zh, launch.pausedUntil)}`
        : item.needsNewerPlugin
        ? zh ? `已启用“${item.name}”，更新星枢插件后生效。` : `${item.name} is on. It takes effect once the plugin is updated.`
        : unsure
          ? zh ? `已启用“${item.name}”。` : `${item.name} is on.`
          : zh ? `已启用“${item.name}”，下次启动游戏时生效。` : `${item.name} is on from the next launch.`
      : zh ? `已停用“${item.name}”。` : `${item.name} is off.`;
  };

  const isStaleFingerprint = (raw: string) =>
    raw.includes('游戏已更新') || raw.includes('外部修改') || raw.includes('指纹已变化') || raw.includes('已停止还原');

  const forgetStaleAction = (item: ModItem) => {
    if (!item.canRemove || (!item.droppedRecord && !item.localState)) return undefined;
    return {
      label: zh ? '仅清理失效记录（不动游戏文件）' : 'Clear stale record only',
      run: async () => {
        if (!begin(item.key)) return;
        const about = { key: item.key, name: item.name };
        try {
          const message = item.droppedRecord
            ? await api.restoreDroppedMod(installationId, item.droppedRecord.modId, true)
            : await api.workshopRestoreMod(installationId, item.localState!.modId, true);
          await reloaded();
          setNotice({ kind: 'ok', text: withoutTempId(message) || (zh ? `已清理“${item.name}”的失效记录。` : `Cleared stale record for ${item.name}.`), about });
        } catch (clearErr) {
          setNotice({ kind: 'error', text: errorText(clearErr, zh), about });
          reload();
        } finally {
          finish();
        }
      },
    };
  };

  /** 这一轮没切成的开关。只有一个时说是哪个、为什么；好几个时一次说全，原因都一样才写原因。 */
  const switchTrouble = (failed: ReadonlyMap<string, { item: ModItem; name: string; on: boolean; why: string; raw: string }>): ModsNotice => {
    const list = [...failed.entries()];
    const [key, { item, name, on, why, raw }] = list[list.length - 1];
    if (list.length === 1) {
      return {
        kind: 'error',
        text: zh ? `未能${on ? '启用' : '停用'}“${name}”。${why}` : `${name} was not turned ${on ? 'on' : 'off'}. ${why}`,
        about: { key, name },
        action: isStaleFingerprint(raw) ? forgetStaleAction(item) : undefined,
      };
    }
    const names = list.map(([, entry]) => `“${entry.name}”`).join(zh ? '、' : ', ');
    const same = list.every(([, entry]) => entry.why === why);
    return {
      kind: 'error',
      text: zh
        ? `未能更改 ${list.length} 个模组的开关：${names}。${same ? why : '请逐个重试，查看原因。'}`
        : `${list.length} switches were not changed: ${names}. ${same ? why : 'Try them one by one to see why.'}`,
      about: { key, name },
    };
  };

  /** 点一下开关：马上翻过去，再一个一个去切。连着点几个也不丢。hush：切成了不出声，留着画面上的那一句。 */
  const toggle = async (item: ModItem, hush = false) => {
    if (!item.canSwitch || !(item.native ? isTauriRuntime() : ready)) return;
    // 正在装、卸、应用方案时不收；正在切别的开关时收下排队。
    if (busy.current && !draining.current) return;
    const on = !(wishedNow.current.get(item.key)?.on ?? item.enabled);
    const job = { item, on, turn: wish(item.key, on), hush };
    switchQueue.current = [...switchQueue.current.filter((entry) => entry.item.key !== item.key), job];
    if (draining.current) return;
    busy.current = true;
    own.current = true;
    draining.current = true;
    setSwitching(true);
    const failed = new Map<string, { item: ModItem; name: string; on: boolean; why: string; raw: string }>();
    try {
      for (let next = switchQueue.current.shift(); next; next = switchQueue.current.shift()) {
        const { key } = next.item;
        const item = foundNow.current.find((entry) => entry.key === key) ?? next.item;
        // 点过去又点回来，还没轮到它：本来就是这样，不用动。
        if ((switched.current.get(key)?.on ?? item.enabled) === next.on) {
          landed.current = next.turn;
          continue;
        }
        // 上一个模组下载到哪里，和这一个无关。
        setProgress(null);
        setPendingKey(key);
        try {
          const text = await switchOne(item, next.on);
          land(key, next.on, next.turn);
          const recovered = failed.delete(key);
          // 开关自己已经翻过去了，不再另外说一句；上一次操作留下的提示也到此为止。这句只念给读屏软件听。
          // 这一轮有没切成的，原因要留着，不能被后面切成的换掉。
          if (!failed.size) {
            if (!next.hush) setNotice({ kind: 'ok', text, quiet: true });
          } else if (recovered) setNotice(switchTrouble(failed));
        } catch (issue) {
          unwish(key, next.turn);
          landed.current = next.turn;
          failed.set(key, { item, name: item.name, on: next.on, why: errorText(issue, zh), raw: errorMessage(issue) });
          setNotice(switchTrouble(failed));
        }
      }
    } finally {
      draining.current = false;
      setSwitching(false);
      finish();
      // 只重读本机：切开关不会让工坊的清单变，不用每点一下都去问一次服务器。
      refreshLocal();
    }
  };

  /**
   * 装好以后说的一句话。后端的原话讲的是怎么核验、怎么备份，换成玩家要知道的：
   * 装好的是哪个、什么时候生效、有没有跳过的文件、还差哪一步。
   */
  const installedText = (item: ModItem, result: WorkshopInstallResult, updating: boolean): string => {
    const { name } = item;
    // 只是下载好，启用时才装进游戏。
    if (result.phase === 'downloaded') {
      return updating
        ? zh ? `已下载“${name}”的新版本，启用后生效。` : `The new version of ${name} is downloaded. Turn it on to use it.`
        : zh ? `已下载“${name}”，启用后才会安装到游戏中。` : `${name} is downloaded. Turn it on to put it in the game.`;
    }
    // 更新之前是停用的，更新完还是停用。
    if (result.phase === 'disabled') return zh ? `已更新“${name}”，仍为停用状态。` : `${name} is updated and stays off.`;
    const did = updating ? (zh ? `已更新“${name}”` : `${name} is updated`) : zh ? `已安装“${name}”` : `${name} is installed`;
    const when =
      launch.waitsForPlugin && item.viaPlugin()
        ? zh ? `${needsPlugin(launch.blocker, zh)}。` : `It ${needsPlugin(launch.blocker, zh)}.`
        : zh ? '下次启动游戏时生效。' : 'It takes effect on the next launch.';
    const skipped = Number(/已跳过 (\d+) 个冲突文件/.exec(result.message)?.[1] ?? 0);
    const images = Number(/其中 (\d+) 张贴图/.exec(result.message)?.[1] ?? 0);
    return [
      skipped
        ? zh ? `${did}，跳过了 ${skipped} 个冲突文件。其余内容${when}` : `${did}, skipping ${counted(skipped, 'conflicting file')}. ${when}`
        : zh ? `${did}，${when}` : `${did}. ${when}`,
      images
        ? zh ? `其中 ${images} 张图片要启用“立绘替换”，并使用它的默认文件夹，才会显示。` : ` ${counted(images, 'image needs', 'images need')} the portrait replacement mod, using its default folder.`
        : '',
    ].join('');
  };

  type InstallOutcome = { kind: 'done' | 'conflict' | 'stale' | 'busy' | 'failed'; text: string };
  /** 装一个或更新一个，只管做和说结果，忙碌状态和提示由调用的地方管。 */
  const installOne = async (item: ModItem, skipConflicts: boolean): Promise<InstallOutcome> => {
    const updating = item.hasUpdate;
    const selected = item.updateVersionId;
    if (item.needsVersionChoice && !selected) {
      return {
        kind: 'failed',
        text: zh ? '请打开模组介绍，在“其他版本”中选择要安装的款式。'
          : 'Choose a package under “Other versions” on the mod page.',
      };
    }
    try {
      const remote = detailed.get(item.id) ?? workshopItems.find((entry) => entry.id === item.workshopId);
      const file = selected ? remote?.versions?.find((entry) => entry.id === selected) : undefined;
      const expectedVersionSha256 = item.updateVersionSha256;
      if (selected && !expectedVersionSha256) {
        return { kind: 'failed', text: zh ? '请先刷新工坊列表，再更新此模组。' : 'Refresh the workshop before updating this mod.' };
      }
      const result = await api.workshopDownloadAndInstall({
        installationId,
        modId: item.workshopId ?? item.id,
        skipConflicts,
        replaceExisting: updating || Boolean(selected),
        versionId: selected,
        expectedVersionSha256,
      });
      const bytesReceived = file?.sizeBytes ?? remote?.sizeBytes;
      if (remote && bytesReceived) void reportWorkshopDownloadComplete(remote.id, { bytesReceived, versionId: selected });
      return { kind: 'done', text: installedText(item, result, updating) };
    } catch (issue) {
      const message = errorMessage(issue);
      const code = errorCode(issue);
      if (code === 'MOD_INSTALL_IN_PROGRESS' || message.includes('正在处理')) {
        return { kind: 'busy', text: zh ? '另一个模组正在安装，请等待完成后重试。' : 'Another mod is still installing. Try again once it finishes.' };
      }
      // 只有后端自己说可以跳过时才给那个按钮。插件文件夹重名之类的冲突，跳过了照样装不上。
      if (!skipConflicts && code !== 'PLUGIN_TARGET_CONFLICT' && message.includes('跳过冲突文件')) {
        return { kind: 'conflict', text: withoutTempId(message) };
      }
      if (isStaleFingerprint(message)) {
        return { kind: 'stale', text: errorText(issue, zh) };
      }
      return { kind: 'failed', text: errorText(issue, zh) };
    }
  };

  /** 文件和别的模组冲突时，提示上带的那个按钮。后端的说明里就是这么叫它的，两边的字要一样。 */
  const skipAction = (item: ModItem) => ({
    label: zh ? '跳过冲突文件继续安装' : 'Skip the conflicting files and install',
    run: () => void runInstall(item, true),
  });

  const runInstall = async (item: ModItem, skipConflicts: boolean) => {
    if (!item.workshopId || !begin(item.key)) return;
    const about = { key: item.key, name: item.name };
    setProgress({
      percent: 2,
      detail: item.hasUpdate
        ? zh ? `正在准备更新“${item.name}”…` : `Preparing the update for ${item.name}…`
        : zh ? `正在准备下载“${item.name}”…` : `Preparing ${item.name}…`,
    });
    setNotice(null);
    const outcome = await installOne(item, skipConflicts);
    if (outcome.kind === 'busy') {
      // 后端正忙着别处发起的安装：进度接着听后端的，等它说完成。
      own.current = false;
      setNotice({ kind: 'info', text: outcome.text });
      reload();
    } else {
      if (outcome.kind === 'done') await reloaded();
      else reload();
      setNotice({
        kind: outcome.kind === 'done' ? 'ok' : 'error',
        text: outcome.text,
        about,
        update: item.hasUpdate,
        action:
          outcome.kind === 'conflict'
            ? skipAction(item)
            : outcome.kind === 'stale'
              ? forgetStaleAction(item)
              : undefined,
      });
      finish();
    }
  };

  const choosePackage = (item: ModItem) =>
    navigate(`/mod/${encodeURIComponent(item.workshopId ?? item.id)}#versions`);

  const updateAll = async () => {
    const updates = live.current.mine.filter((item) => item.hasUpdate && item.workshopId);
    const manual = updates.filter((item) => item.needsVersionChoice);
    const list = updates.filter((item) => !item.needsVersionChoice);
    if (!list.length) {
      if (manual.length) choosePackage(manual[0]);
      return;
    }
    if (list.length === 1 && !manual.length) {
      await runInstall(list[0], false);
      return;
    }
    if (!begin(list[0].key)) return;
    setNotice(null);
    const done: ModItem[] = [];
    const failed: Array<{ item: ModItem; outcome: InstallOutcome }> = [];
    for (const [index, item] of list.entries()) {
      const text = (at: number, total: number) => (zh ? `正在更新“${item.name}”（${at} / ${total}）…` : `Updating ${item.name} (${at} / ${total})…`);
      batch.current = { index, total: list.length, text };
      setPendingKey(item.key);
      setProgress({ percent: (index / list.length) * 100, detail: text(index + 1, list.length) });
      const outcome = await installOne(item, false);
      if (outcome.kind === 'done') done.push(item);
      else failed.push({ item, outcome });
      // 后端正忙着别处发起的安装，后面的也都轮不到，先停下。
      if (outcome.kind === 'busy') break;
    }
    if (done.length) await reloaded();
    else reload();
    // 没更新成的只有一个时，把原因和补救的按钮一起给出来；好几个时说清是哪几个，去模组页逐个处理。
    const only = failed.length === 1 ? failed[0] : undefined;
    const left = failed.map(({ item }) => `“${item.name}”`).join(zh ? '、' : ', ');
    const updated = done.length ? (zh ? `已更新 ${done.length} 个模组，下次启动游戏时生效。` : `Updated ${counted(done.length, 'mod')}. The changes take effect on the next launch.`) : '';
    setNotice({
      kind: failed.length ? 'error' : manual.length ? 'info' : 'ok',
      text: [
        updated,
        manual.length ? (zh ? `另有 ${manual.length} 个模组需要手动选择版本，已保留原包。`
          : ` ${counted(manual.length, 'mod needs', 'mods need')} a version choice. No files were replaced for ${manual.length === 1 ? 'it' : 'them'}.`) : '',
        only
          ? zh ? `${left}没有更新：${only.outcome.text}` : ` ${left} was not updated: ${only.outcome.text}`
          : failed.length
            ? zh ? `${left}没有更新，请在模组页逐个更新，查看原因。` : ` ${left} were not updated. Update them one by one on the Mods page to see why.`
            : '',
      ].join(''),
      about: only ? { key: only.item.key, name: only.item.name } : undefined,
      update: true,
      action: only?.outcome.kind === 'conflict' ? skipAction(only.item)
        : manual.length ? { label: zh ? '选择版本' : 'Choose version', run: () => choosePackage(manual[0]) } : undefined,
    });
    finish();
  };

  const install = async (item: ModItem, file?: WorkshopVersionEntry) => {
    if (!file && item.needsVersionChoice) {
      choosePackage(item);
      return;
    }
    // Keep the exact choice across the code confirmation and any conflict retry.
    if (file && !isHostedVariant(item.workshopId ?? item.id, file)) {
      setNotice({ kind: 'error', text: zh ? '请刷新工坊后重新选择版本。' : 'Refresh the workshop and choose a version again.' });
      return;
    }
    const chosen = file ? {
      ...item, updateVersionId: file.id, updateVersionSha256: file.sha256,
      containsCode: item.containsCode || Boolean(file.containsCode || file.dllFiles?.length),
    } : item;
    if (chosen.containsCode && (!chosen.mine || (file && !item.containsCode))) {
      setCodeConfirm(chosen);
      return;
    }
    await runInstall(chosen, false);
  };

  const remove = async (item: ModItem) => {
    if (!item.canRemove || !begin(item.key)) return;
    const about = { key: item.key, name: item.name };
    try {
      const message = item.droppedRecord
        ? await api.restoreDroppedMod(installationId, item.droppedRecord.modId)
        : item.localState
          ? await api.workshopRestoreMod(installationId, item.localState.modId)
          : '';
      await reloaded();
      setNotice({ kind: 'ok', text: withoutTempId(message) || (zh ? `已卸载“${item.name}”。` : `Removed ${item.name}.`), about });
    } catch (issue) {
      const raw = errorMessage(issue);
      setNotice({
        kind: 'error',
        text: errorText(issue, zh),
        about,
        action: isStaleFingerprint(raw) ? forgetStaleAction(item) : undefined,
      });
      reload();
    } finally {
      finish();
    }
  };

  /** 全部启用、全部停用之前记下现在的样子，提示里给“撤销”用。原版立绘不归方案管，但这两个动作会动到它，单独记。 */
  const undoBatch = () => {
    const before = capturePreset('', live.current.presetItems);
    const beforeName = currentPreset?.name ?? '';
    const native = live.current.mine.find((item) => item.native);
    return {
      label: zh ? '撤销' : 'Undo',
      run: async () => {
        if (live.current.starting) return;
        await switchTo(before, beforeName, false);
        const now = live.current.mine.find((item) => item.native);
        // 这一个切成了不另外说，画面上留着“已恢复到之前的开关”那一句。
        if (native && now?.canSwitch && now.enabled !== native.enabled) await toggle(now, true);
      },
    };
  };

  const enableAllOfficial = async () => {
    const undo = undoBatch();
    if (!begin(BATCH_KEY)) return;
    batch.current = {
      index: 0,
      total: 0,
      counted: true,
      text: (at, total) => (zh ? `正在启用全部官方模组（${at} / ${total}）…` : `Turning on every official mod (${at} / ${total})…`),
    };
    setNotice(null);
    setProgress({ percent: 4, detail: zh ? '正在启用全部官方模组…' : 'Turning on every official mod…' });
    try {
      const res = await invoke<{ installedCount: number; enabledCount: number; totalCount: number; newlyInstalledIds?: string[] }>(
        'launcher_install_all_official_mods',
        { installationId, includeCore: true },
      );
      if (res.newlyInstalledIds?.length) void reportOfficialModulesInstalled(res.newlyInstalledIds, 'pc');
      // 这一步顺带装上了星枢插件，先让各处改口、把清单读成新的，再出提示。
      await launch.recheck(true);
      await reloaded();
      const stopped = live.current.mine.filter((item) => item.paused).map((item) => item.name);
      const all = zh ? `已启用全部 ${res.totalCount} 个官方模组，下次启动游戏时生效。` : `All ${res.totalCount} official mods are on.`;
      setNotice({
        kind: 'ok',
        text: stopped.length ? pausedAfter(all, stopped, live.current.pausedUntil, zh) : all,
        action: { label: undo.label, run: () => void undo.run() },
        start: 'batch',
      });
    } catch (issue) {
      // 这一步会先装星枢插件，装不上就整个停下，一个模组也没有启用。
      if (isCoreConflict(issue)) await showCoreConflict(undefined, true);
      // 插件要用的文件被别的插件换过：和单独装插件时一样，列出文件，备份后就能装。
      else if (!(errorCode(issue) === 'INCOMPATIBLE' && launch.pluginIssue?.kind === 'files' && (await explainConflicts(true).catch(() => false)))) {
        const reason = errorCode(issue) === 'INCOMPATIBLE' && launch.pluginIssue ? `${launch.pluginIssue.title}${zh ? '。' : '.'}` : errorText(issue, zh);
        setNotice({
          kind: 'error',
          text: errorCode(issue) === 'INCOMPATIBLE' ? (zh ? `未能启用官方模组。${reason}` : `No mods were turned on. ${reason}`) : reason,
          start: 'batch',
        });
      }
      void launch.recheck(true);
      reload();
    } finally {
      finish();
    }
  };

  const disableAllOfficial = async () => {
    const undo = undoBatch();
    // 后端答复的个数把本来就停用着的也算进去了，自己数。Steam 上不会动“原版立绘”。
    const on = live.current.mine.filter((item) => item.source === 'official' && item.enabled && !(item.native && nativeArt?.mode === 'steam_native')).length;
    if (!begin(BATCH_KEY)) return;
    batch.current = {
      index: 0,
      total: 0,
      counted: true,
      text: (at, total) => (zh ? `正在停用全部官方模组（${at} / ${total}）…` : `Turning off every official mod (${at} / ${total})…`),
    };
    setNotice(null);
    setProgress({ percent: 5, detail: zh ? '正在停用全部官方模组…' : 'Turning off every official mod…' });
    try {
      await invoke('launcher_uninstall_all_official_mods', { installationId });
      await reloaded();
      setNotice({
        kind: 'ok',
        text: zh ? `已停用 ${on} 个官方模组。` : `Turned off ${counted(on, 'official mod')}.`,
        action: { label: undo.label, run: () => void undo.run() },
      });
    } catch (issue) {
      setNotice({ kind: 'error', text: errorText(issue, zh) });
      reload();
    } finally {
      finish();
    }
  };

  const core = { key: CORE_KEY, name: zh ? '星枢插件' : 'XingShu plugin' };

  const inspectConflicts = () => invoke<ConflictInspectReport>('launcher_inspect_conflicts', { installationId });

  /**
   * 有文件和星枢插件冲突：列出是哪些，说清备份安装会把它们移走，由用户决定。
   * batch：是“启用全部官方模组”时查出来的，插件没装上，模组也就一个都没启用，装好以后接着启用。
   * broken：插件要替换的那个文件本身不是原版，写在前面的说明。它不在列出的文件里，备份以后会重新下载原版。
   */
  const showCoreConflict = async (known?: ConflictInspectReport, batch = false, broken = '') => {
    // 插件要用的文件不认得时，原因本来就写着，不用再记一笔：文件恢复以后那条会自己消失，记下的这一笔不会。
    if (launch.disk?.state === 'installable') launch.noteConflict(true);
    const report = known ?? (await inspectConflicts().catch(() => undefined));
    const n = report?.items.length ?? 0;
    const redo = broken && (zh ? `${broken}安装时会将它备份，并重新下载原版文件，需要联网。` : `${broken} Installing backs it up and downloads the original again, which needs an internet connection. `);
    const what = redo && !n
      ? redo
      : redo + (n
      ? zh
        ? `以下 ${n} 项与星枢插件冲突。点击“备份后安装”，会先将它们备份到游戏文件夹的“.xingshu-backup”中，再移除它们并安装星枢插件。之后卸载插件时，这些文件不会自动还原。`
        : `${n === 1 ? 'This item conflicts' : `These ${n} items conflict`} with the XingShu plugin. “Back them up, then install” copies them to “.xingshu-backup” in the game folder, removes them and installs the plugin. Removing the plugin later does not put them back.`
      : zh
        ? '游戏文件夹中有与星枢插件冲突的文件。点击“备份后安装”，会先备份并移除它们，再安装星枢插件。之后卸载插件时，这些文件不会自动还原。'
        : 'Some files conflict with the XingShu plugin. “Back them up, then install” backs them up, removes them and installs the plugin. Removing the plugin later does not put them back.');
    setNotice({
      kind: 'error',
      text: !batch
        ? what
        : zh
          ? `未能启用官方模组。${what}安装完成后，会继续启用全部官方模组。`
          : `No mods were turned on. ${what} Every official mod is then turned on.`,
      files: report?.items.map((item) => ({
        path: item.relativePath,
        // 这一类不在游戏文件夹里，后端打开的会是别的位置。
        open: item.category === 'locallow-file' ? undefined : () => void invoke('launcher_reveal_conflict_item', { installationId, relativePath: item.relativePath }).catch(() => {}),
      })),
      action: {
        label: zh ? '备份后安装' : 'Back them up, then install',
        run: async () => {
          if ((await installCore(true)) && batch) await enableAllOfficial();
        },
      },
      about: core,
    });
  };

  const inspectCore = async () => {
    if (!begin(CORE_KEY)) return;
    setProgress({ percent: 30, detail: zh ? '正在检查冲突文件…' : 'Checking the files…' });
    setNotice(null);
    try {
      if (!(await explainConflicts())) {
        // 没有冲突，说明这期间文件已经恢复，先把插件的状态重读一遍，再说结果。
        launch.noteConflict(false);
        await launch.recheck();
        setNotice({ kind: 'info', text: zh ? '未发现冲突文件。' : 'No conflicting files were found.', about: core });
      }
    } catch (issue) {
      setNotice({ kind: 'error', text: errorText(issue, zh), about: core });
    } finally {
      finish();
    }
  };

  /** 查一遍冲突的文件，有就列出来。没有查出来时返回 false，由调用的地方说。batch 见 showCoreConflict。 */
  const explainConflicts = async (batch = false): Promise<boolean> => {
    const report = await inspectConflicts();
    if (report.targetState === 'incompatible') {
      // 认不出是哪个插件改的，也可能是文件不完整。后端能重新下载原版的，和冲突一样备份后安装；不能的，只能先让游戏自己更新。
      const broken = zh ? '星枢插件要用的游戏文件不是游戏原版，可能已损坏或被改过。' : 'A game file the XingShu plugin needs is not the original. It may be damaged or changed.';
      if (report.canReplace) await showCoreConflict(report, batch, broken);
      else setNotice({
        kind: 'error',
        text: zh
          ? `${broken}如果安装过其他插件，请先卸载它。然后启动游戏进入一次大厅，退出游戏后重新检查。`
          : `${broken} If you use another plugin, remove it first. Then launch the game to the lobby once, quit it, and check again.`,
        action: {
          label: zh ? '重新检查' : 'Check again',
          run: () => {
            setNotice(null);
            void launch.refresh();
          },
        },
        about: core,
      });
    } else if (report.hasConflicts) await showCoreConflict(report, batch);
    else return false;
    return true;
  };

  const moveLoaders = async (list: Loader[], restore: boolean) => {
    if (!list.length || !begin(LOADERS_KEY)) return;
    setNotice(null);
    const names = fileNames(list, zh);
    try {
      await invoke('launcher_move_loaders', { installationId, files: list.map((item) => item.file), restore });
      await reloaded();
      setNotice({
        kind: 'ok',
        text: restore
          ? zh ? `已恢复 ${names}，下次启动游戏时生效。` : `${names} restored. It takes effect on the next launch.`
          : zh ? `已停用其他插件（${names}）。需要时可在“检查与反馈”页恢复。` : `Other plugins are off (${names}). You can put them back on the Checks & feedback page.`,
        action: { label: zh ? '撤销' : 'Undo', run: () => void moveLoaders(list, !restore) },
        start: 'loaders',
      });
    } catch (issue) {
      setNotice({ kind: 'error', text: errorText(issue, zh), start: 'loaders' });
      refreshLocal();
    } finally {
      finish();
    }
  };

  const keepLoaders = () => {
    if (!askedLoaders.length) return;
    const next = [...keptLoaders, ...askedLoaders.map((item) => item.stamp)].slice(-20);
    setKeptLoaders(next);
    rememberKept(installationId, next);
  };

  const installCore = async (replaceConflicts = false): Promise<boolean> => {
    if (!begin(CORE_KEY)) return false;
    let done = false;
    setInstallingCore(true);
    // 点的是“立即更新”还是“立即安装”，完成后的说法要对得上。
    const updating = launch.componentUpdate;
    setProgress({
      percent: 4,
      detail: updating ? (zh ? '正在下载并更新星枢插件…' : 'Updating the XingShu plugin…') : zh ? '正在下载并安装星枢插件…' : 'Installing the XingShu plugin…',
    });
    setNotice(null);
    try {
      const value = await invoke<LauncherDiskState>('launcher_install', { installationId, replaceConflicts });
      launch.notePluginChange(value);
      done = true;
      const stopped = pausedModules(value);
      const names = live.current.mine.filter((item) => item.enabled && item.officialMod && stopped.includes(item.officialMod.id)).map((item) => item.name);
      const said = updating
        ? zh ? '星枢插件已更新，下次启动游戏时生效。' : 'The XingShu plugin is updated.'
        : names.length
          ? zh ? '星枢插件已安装，下次启动游戏时生效。' : 'The XingShu plugin is installed.'
          : zh ? '星枢插件已安装，已启用的模组下次启动游戏时生效。' : 'The XingShu plugin is installed.';
      setNotice({
        kind: 'ok',
        text: names.length ? pausedAfter(said, names, pausedUntil(value), zh) : said,
        about: core,
      });
    } catch (issue) {
      if (isCoreConflict(issue)) await showCoreConflict();
      else {
        const why = errorText(issue, zh);
        // 安装助手先移走冲突的文件再装插件，装到一半失败，那些文件不会自己回来。
        const moved = replaceConflicts && errorCode(issue) === 'INSTALL_FAILED' && !why.includes('未修改任何游戏文件');
        setNotice({
          kind: 'error',
          // 原因的末尾可能是日志的位置，后面不能再接字。
          text: moved ? (zh ? `冲突的文件可能已移到游戏文件夹的“.xingshu-backup”中。${why}` : `The conflicting files may already be in “.xingshu-backup” in the game folder. ${why}`) : why,
          about: core,
        });
      }
      void launch.recheck();
    } finally {
      finish();
      reload();
    }
    return done;
  };

  const uninstallCore = async () => {
    if (!begin(CORE_KEY)) return;
    setProgress({ percent: 40, detail: zh ? '正在卸载星枢插件，还原游戏文件…' : 'Removing the plugin and restoring the game files…' });
    try {
      const value = await invoke<LauncherDiskState>('launcher_restore', { installationId });
      launch.notePluginChange(value);
      const stillThere = value.state === 'updateAvailable' || value.state === 'installed';
      // 还有开着的、靠插件运行的模组时，下次从星枢启动会把插件再装上。刚说完“已还原”，这件事要当场讲清楚。
      // 当前的游戏版本装不上的，启动时也不会再装。
      const users = stillThere || pluginIssueKind(value) === 'version' ? [] : live.current.mine.filter((item) => item.enabled && item.needsCore);
      const back = !users.length
        ? ''
        : zh
          ? `仍有 ${users.length} 个已启用的模组需要星枢插件，从星枢启动游戏时会重新安装插件。如需保持现在的样子，请先停用${users.length === 1 ? '这个' : '这些'}模组。`
          : ` ${users.length === 1 ? 'One mod that is still on needs' : `${users.length} mods that are still on need`} the plugin, so launching from XingShu installs it again. To keep the game as it is, turn ${users.length === 1 ? 'it' : 'them'} off first.`;
      setNotice({
        kind: stillThere ? 'error' : 'ok',
        text: removedText(value, zh) + back,
        about: core,
        // 只有官方模组要靠它时，一下就能全部停用；还有别的模组时，要玩家自己去选。
        action:
          users.length && users.every((item) => item.source === 'official')
            ? { label: zh ? '停用全部官方模组' : 'Turn off all official mods', run: () => void disableAllOfficial() }
            : undefined,
      });
    } catch (issue) {
      setNotice({ kind: 'error', text: errorText(issue, zh), about: core });
      void launch.recheck();
    } finally {
      finish();
      reload();
    }
  };

  const noteDetail = (detail: WorkshopModItem) => {
    // 还没过审的、作者设为不公开的，只有作者自己登录后看得到，启动器下载不到。
    if ((detail.status && detail.status !== 'approved') || detail.visibility === 'private') return;
    setDetailed((prev) => new Map(prev).set(detail.id, detail));
  };

  const openFolder = () => {
    if (!installationId) return;
    void invoke('launcher_open_mods_dir', { installationId }).catch((issue) => setNotice({ kind: 'error', text: errorText(issue, zh) }));
  };

  // -- 模组方案：把一整套开关存起来，以后一键换 ----------------------------
  // 只管“装了、能开关”的模组；原版立绘改的是游戏自己的设置，不放进方案。
  // 方案只记开关，不带模组本身。记着“现在用的是哪个”：之后再拨开关不会悄悄改掉方案，
  // 只算“在它上面改过”，由玩家决定存进去还是改回去。
  const presetItems = useMemo(
    () =>
      mine
        .filter((item) => item.canSwitch && !item.native)
        .map((item) => ({ key: item.key, name: item.name, enabled: item.enabled, group: item.group })),
    [mine],
  );
  const currentPreset = useMemo(() => resolveCurrentPreset(presets, presetName, presetItems), [presetItems, presetName, presets]);
  const presetDrift = useMemo(
    () => (currentPreset ? presetChanges(presetItems, currentPreset.enabledKeys, currentPreset.knownKeys) : []),
    [currentPreset, presetItems],
  );
  const activePreset = currentPreset && presetDrift.length === 0 ? currentPreset.name : '';

  // 提示条上的“撤销”是过一会儿才点的，那时要用最新的清单，不能用点之前那一份。
  const live = useRef({ mine, presetItems, starting: launch.busy, pausedUntil: launch.pausedUntil, zh });
  live.current = { mine, presetItems, starting: launch.busy, pausedUntil: launch.pausedUntil, zh };

  const writePresets = (next: StoredPreset[]) => {
    setPresets(next);
    try {
      localStorage.setItem(presetStorageKey(installationId), JSON.stringify(next));
    } catch {
      // 存不进去时方案只在这次打开期间有效。
    }
  };
  const writeCurrent = (name: string) => {
    setPresetName(name);
    try {
      if (name) localStorage.setItem(presetCurrentKey(installationId), name);
      else localStorage.removeItem(presetCurrentKey(installationId));
    } catch {
      // 同上。
    }
  };

  const presetNameIssue = (rawName: string, except = '') => {
    const name = rawName.trim().slice(0, MAX_PRESET_NAME);
    if (!name || !installationId) return zh ? '请输入方案名称。' : 'Enter a name for the preset.';
    if (name !== except && presets.some((preset) => preset.name === name)) {
      return zh ? `已存在名为“${name}”的方案，请使用其他名称。` : `A preset named “${name}” already exists.`;
    }
    return '';
  };

  const savePreset = (rawName: string) => {
    const issue = presetNameIssue(rawName);
    if (issue) return issue;
    if (presets.length >= MAX_PRESETS) return zh ? `最多可保存 ${MAX_PRESETS} 个方案，请先删除不需要的方案。` : `Up to ${MAX_PRESETS} presets. Delete one first.`;
    const name = rawName.trim().slice(0, MAX_PRESET_NAME);
    writePresets([...presets, capturePreset(name, presetItems, Date.now())]);
    writeCurrent(name);
    setNotice({ kind: 'ok', text: zh ? `已保存方案“${name}”，并设为当前方案。` : `Saved “${name}” and set it as the current preset.` });
    return '';
  };

  const updatePreset = (name: string) => {
    if (!presets.some((preset) => preset.name === name)) return;
    writePresets(presets.map((preset) => (preset.name === name ? capturePreset(name, presetItems, Date.now()) : preset)));
    writeCurrent(name);
    setNotice({ kind: 'ok', text: zh ? `已将当前的模组开关保存到方案“${name}”。` : `Saved the current switches to “${name}”.` });
  };

  const renamePreset = (name: string, rawNext: string) => {
    const issue = presetNameIssue(rawNext, name);
    if (issue) return issue;
    const next = rawNext.trim().slice(0, MAX_PRESET_NAME);
    if (next === name) return '';
    writePresets(presets.map((preset) => (preset.name === name ? { ...preset, name: next } : preset)));
    if (currentPreset?.name === name) writeCurrent(next);
    return '';
  };

  const deletePreset = (name: string) => {
    writePresets(presets.filter((preset) => preset.name !== name));
    if (presetName === name) writeCurrent('');
    setNotice({ kind: 'ok', text: zh ? `已删除方案“${name}”，模组和当前开关不受影响。` : `Deleted “${name}”. Mods and switches are unaffected.` });
  };

  const listNames = (names: string[]) =>
    names.length <= 3 ? names.join(zh ? '、' : ', ') : zh ? `${names.slice(0, 2).join('、')}等 ${names.length} 个模组` : `${names.slice(0, 2).join(', ')} and ${names.length - 2} more`;

  /** 把开关切换为 target 记录的状态。undo：完成后在提示里给“撤销”，撤销时换回应用之前的那一套。 */
  const switchTo = async (target: StoredPreset, nextCurrent: string, undo: boolean) => {
    // 正在启动时后端在往游戏文件夹里写，这时改开关会一半新一半旧。
    if (live.current.starting) return;
    const before = capturePreset('', live.current.presetItems);
    const beforeName = currentPreset?.name ?? '';
    const changes = presetChanges(live.current.presetItems, target.enabledKeys, target.knownKeys);
    const restored = zh ? '已恢复到之前的开关。' : 'Restored the previous switches.';
    if (!changes.length) {
      // 开关本来就是这套：只是认下“现在用的是它”。
      writeCurrent(nextCurrent);
      if (!undo) setNotice({ kind: 'ok', text: restored });
      else if (nextCurrent) setNotice({ kind: 'ok', text: zh ? `当前开关已与方案“${nextCurrent}”一致，无需切换。` : `The switches already match “${nextCurrent}”.` });
      return;
    }
    if (!begin('preset')) return;
    setNotice(null);
    const total = changes.length;
    const title = undo ? nextCurrent : '';
    setApplying({ name: title, done: 0, total });
    const done: PresetChange[] = [];
    try {
      for (const change of changes) {
        const item = live.current.mine.find((entry) => entry.key === change.key);
        if (!item) continue;
        setProgress(null);
        setPendingKey(item.key);
        await flip(item, change.enabled);
        done.push(change);
        land(item.key, change.enabled, wish(item.key, change.enabled));
        setApplying({ name: title, done: done.length, total });
      }
      writeCurrent(nextCurrent);
      const on = done.filter((change) => change.enabled).map((change) => change.name);
      const off = done.filter((change) => !change.enabled).map((change) => change.name);
      const what = [
        on.length ? (zh ? `启用了${listNames(on)}` : `enabled ${listNames(on)}`) : '',
        off.length ? (zh ? `停用了${listNames(off)}` : `disabled ${listNames(off)}`) : '',
      ]
        .filter(Boolean)
        .join(zh ? '，' : '; ');
      // 刚启用的里面有要靠星枢插件的，而插件装不上：不能说下次启动就生效。
      const waitsForPlugin =
        launch.waitsForPlugin &&
        done.some((change) => {
          const item = change.enabled ? live.current.mine.find((entry) => entry.key === change.key) : undefined;
          return item?.viaPlugin() || item?.localState?.phase === 'downloaded';
        });
      const late = done.some((change) => change.enabled && live.current.mine.some((entry) => entry.key === change.key && entry.needsNewerPlugin));
      const paused = done.some((change) => change.enabled && live.current.mine.some((entry) => entry.key === change.key && entry.paused));
      const when = waitsForPlugin
        ? canInstall(launch.blocker)
          ? zh ? '需要星枢插件的模组，安装插件后才会生效。' : 'Mods that need the plugin take effect once it is installed.'
          : zh ? `需要星枢插件的模组${needsPlugin(launch.blocker, zh)}。` : `Mods that need the plugin ${needsPlugin(launch.blocker, zh)}.`
        : paused
        ? pausedRest(zh, launch.pausedUntil)
        : late
        ? zh ? '新增的官方模组更新星枢插件后生效，其余下次启动游戏时生效。' : 'Newly added official mods take effect once the plugin is updated, the rest on the next launch.'
        : zh ? '下次启动游戏时生效。' : 'Takes effect on the next launch.';
      setNotice({
        kind: 'ok',
        // 撤销后可能又回到某个方案上，还带着没保存的修改，所以不说“已应用方案”。
        text: undo
          ? zh ? `已应用方案“${nextCurrent}”：${what}。${when}` : `Applied “${nextCurrent}”: ${what}. ${when}`
          : zh ? `已恢复到之前的开关：${what}。` : `Restored the previous switches: ${what}.`,
        short: undo ? (zh ? `已应用方案“${nextCurrent}”。${when}` : `Applied “${nextCurrent}”. ${when}`) : restored,
        action: undo ? { label: zh ? '撤销' : 'Undo', run: () => void switchTo(before, beforeName, false) } : undefined,
      });
    } catch (issue) {
      setNotice({
        kind: 'error',
        text: zh
          ? `${undo ? '应用方案' : '恢复之前的开关'}时中断：已切换 ${done.length} 个开关，剩余 ${changes.length - done.length} 个未处理。${errorText(issue, zh)}`
          : `Switching stopped after ${done.length} of ${counted(changes.length, 'change')}: ${errorText(issue, zh)}`,
      });
    } finally {
      setApplying(null);
      finish();
      refreshLocal();
    }
  };

  const applyPreset = (preset: StoredPreset) => switchTo(preset, preset.name, true);

  return {
    zh,
    ready,
    listed: ready && Boolean(catalog),
    loading,
    items,
    mine,
    workshop,
    workshopLoading,
    workshopError,
    workshopStale: !workshopFresh && workshopItems.length > 0,
    retryWorkshop,
    enabledCount,
    updatableCount,
    adaptCount,
    enabledNeedCore,
    usesCore,
    blockedCount,
    lateCount,
    pausedCount,
    newInPlugin,
    pendingKey,
    installingCore,
    switching,
    changingFiles,
    launchQueued,
    startGame,
    applying,
    progress,
    notice,
    clearNotice: () => setNotice(null),
    codeConfirm,
    confirmCodeInstall: () => {
      const item = codeConfirm;
      setCodeConfirm(null);
      if (item) void runInstall(item, false);
    },
    cancelCodeInstall: () => {
      setCodeConfirm(null);
    },
    toggle,
    install,
    updateAll,
    remove,
    enableAllOfficial,
    disableAllOfficial,
    loaders: loadersHere,
    loadersToAsk: askedLoaders,
    moveLoaders,
    keepLoaders,
    installCore,
    inspectCore,
    uninstallCore,
    openFolder,
    reload,
    noteDetail,
    presets,
    presetItems,
    currentPreset,
    presetDrift,
    activePreset,
    canSavePreset: ready && presetItems.length > 0,
    savePreset,
    updatePreset,
    renamePreset,
    deletePreset,
    applyPreset,
  };
}

/** 应用方案时，主页、方案页和启动栏上说的话。大标题里不写做到第几个：counted 传 false。 */
export function applyingText({ name, done, total }: NonNullable<ModsController['applying']>, zh: boolean, counted = true): string {
  const step = Math.min(done + 1, total);
  const at = !counted ? '' : zh ? `（${step} / ${total}）` : ` (${step} / ${total})`;
  if (!name) return zh ? `正在恢复到之前的开关${at}…` : `Restoring the previous switches${at}…`;
  return zh ? `正在应用方案“${name}”${at}…` : `Applying “${name}”${at}…`;
}

const ModsContext = createContext<ModsController | null>(null);

export function ModsProvider({ children }: { children: ReactNode }) {
  const value = useModsState();
  return <ModsContext.Provider value={value}>{children}</ModsContext.Provider>;
}

export function useMods(): ModsController {
  const value = useContext(ModsContext);
  if (!value) throw new Error('useMods must be used inside <ModsProvider>');
  return value;
}
