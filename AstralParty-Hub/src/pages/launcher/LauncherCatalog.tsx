import React, { useEffect, useMemo, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { invoke } from '@tauri-apps/api/core';
import { listen } from '@tauri-apps/api/event';
import {
  AlertTriangle,
  ArrowUpRight,
  Blocks,
  BookOpen,
  CheckCircle2,
  Code2,
  Coins,
  Download,
  ExternalLink,
  Eye,
  Film,
  FolderOpen,
  Gamepad2,
  History,
  Images,
  Info,
  Layers,
  LayoutGrid,
  List,
  MapPin,
  Paintbrush,
  Pin,
  PinOff,
  Plus,
  Puzzle,
  Radio,
  ScanSearch,
  RefreshCw,
  RotateCcw,
  Search,
  ShieldCheck,
  SmilePlus,
  Upload,
  UserRound,
  Users,
  Wrench,
  X,
} from 'lucide-react';
import { Link, useLocation, useNavigate } from 'react-router-dom';
import { EmoteReactionBar } from '../../components/platform/EmoteReactionBar';
import { PlatformUserAvatar } from '../../components/platform/PlatformUserAvatar';
import { useTranslation } from '../../i18n';
import { api, type DroppedModRecord, type WorkshopLocalItemState } from '../../shared/api/tauri';
import officialModules from '../../shared/launcherModules.json';
import { usePendingDroppedModPaths } from '../../shared/modDropBridge';
import { isTauriRuntime, openExternalUrl } from '../../shared/runtime';
import { detectWorkshopModUpdate } from '../../shared/workshopUpdate';
import {
  WORKSHOP_CATEGORIES,
  fetchWorkshopModDetail,
  fetchWorkshopMods,
  formatModBytes,
  installKindLabel,
  modPlatformSummaryBadge,
  reportOfficialModulesInstalled,
  reportWorkshopDownloadComplete,
  workshopAssetUrl,
  type WorkshopCategory,
  type WorkshopModItem,
  type WorkshopVersionEntry,
} from '../../shared/workshopClient';
import {
  extensionChannels,
  useExtensionTarget,
} from '../extensions/ExtensionWorkspace';
import { ExternalModsPanel } from '../extensions/ExternalModsPanel';
import { ModDropInspector } from '../extensions/ModDropInspector';
import { PeAndroidModsView } from './PeAndroidModsView';
import { type ConflictInspectReport, type LauncherDiskState, errorMessage } from './launcherModel';
import { useLauncherTheme } from './launcherTheme';
import {
  OFFICIAL_SUB_GROUPS,
  getCategoryVisualMeta,
  getLauncherModuleMeta,
  normalizeModuleSlug,
} from './launcherModMeta';
import {
  MAX_PINNED_TOP_TOOLS,
  findToolByPath,
  usePinnedTopTools,
} from './topBarTools';
import { ModPresetBar, type PresetChange } from './ModPresetBar';
import './launcher.css';

const RETIRED_BUILTIN_OFFICIAL_SLUGS = new Set([
  'custom-lobby-bg',
  'monster-action',
  'auto-social',
  'monster-targeting',
  'monster-cooldown',
  'monster-skill-cd',
  'thinking-time',
  'battle-card-points',
  'quick-thanks',
  'avatar-praise',
  'star-coin-shop',
  'settlement-capture',
]);

type ToolEntry = {
  to: string;
  Icon: typeof Film;
  zh: string;
  en: string;
  detail: string;
  english: string;
};

type ToolGroup = {
  key: string;
  Icon: typeof Film;
  zh: string;
  en: string;
  descZh: string;
  descEn: string;
  items: ToolEntry[];
};

const toolGroups: ToolGroup[] = [
  {
    key: 'player',
    Icon: Film,
    zh: '对局与资料',
    en: 'Matches & players',
    descZh: '支持回放文件和游戏 UID 查询。',
    descEn: 'Analyze replay files and look up game UIDs.',
    items: [
      { to: '/player/replay', Icon: Film, zh: '回放分析', en: 'Replay analysis', detail: '按对局编号或回放文件分析', english: 'Analyze by match ID or replay file' },
      { to: '/player/profile', Icon: UserRound, zh: '玩家资料', en: 'Player profile', detail: '按 UID 查看公开资料', english: 'Look up a public profile by UID' },
      { to: '/player/matches', Icon: History, zh: '对战记录', en: 'Match history', detail: '查看战绩和对局详情', english: 'Review match results and details' },
    ],
  },
  {
    key: 'codex',
    Icon: BookOpen,
    zh: '游戏图鉴',
    en: 'Game codex',
    descZh: '按游戏配置查询属性与效果。',
    descEn: 'Look up stats and effects from the game data.',
    items: [
      { to: '/player/characters', Icon: Users, zh: '角色中心', en: 'Characters', detail: '查询角色技能、装扮与羁绊奖励', english: 'Browse skills, outfits and bond rewards' },
      { to: '/player/cards', Icon: Layers, zh: '卡牌图鉴', en: 'Cards', detail: '查询卡牌效果和异画', english: 'Browse card effects and alternate art' },
      { to: '/player/chips', Icon: Coins, zh: '筹码图鉴', en: 'Chips', detail: '查看筹码品质和效果', english: 'Browse chip tiers and effects' },
      { to: '/player/maps', Icon: MapPin, zh: '地图与场地', en: 'Maps & arenas', detail: '查询地图、玩法和场地效果', english: 'Look up maps, game modes and arena effects' },
    ],
  },
  {
    key: 'online',
    Icon: Gamepad2,
    zh: '联机与网桥',
    en: 'Online play & bridge',
    descZh: '游戏内实时建房、观战同步与本地网桥调试。',
    descEn: 'In-game room creation, spectator sync and local bridge.',
    items: [
      { to: '/room', Icon: Gamepad2, zh: '星枢开房', en: 'XingShu Room', detail: '游戏内发起建房、修改房规、踢人与开始对局', english: 'Create rooms, adjust settings and start matches in-game' },
      { to: '/spectator', Icon: Eye, zh: '星枢观战', en: 'Spectator', detail: '查看已连接的观战会话', english: 'View connected spectator sessions' },
      { to: '/bridge', Icon: Radio, zh: '星枢网桥', en: 'Connection bridge', detail: '查看本机网桥连接和日志', english: 'Inspect local bridge connections and logs' },
    ],
  },
  {
    key: 'launcher',
    Icon: Wrench,
    zh: '启动器维护',
    en: 'Launcher maintenance',
    descZh: '管理授权账号、安装记录与备份。',
    descEn: 'Manage linked accounts, installation records and backups.',
    items: [
      { to: '/player/accounts', Icon: UserRound, zh: '游戏账号', en: 'Game accounts', detail: '连接星枢账号', english: 'Link the XingShu account' },
      { to: '/diagnostics', Icon: ShieldCheck, zh: '组件诊断', en: 'Component diagnostics', detail: '核对游戏、启动组件和连接', english: 'Check game installation and runtime' },
      { to: '/maintenance/transactions?from=tools', Icon: History, zh: '安装记录', en: 'Install history', detail: '查看模组安装与还原记录', english: 'Review mod installation and rollback' },
      { to: '/maintenance/backups?from=tools', Icon: FolderOpen, zh: '备份与还原', en: 'Backups', detail: '查看并恢复文件备份', english: 'Review and restore file backups' },
      { to: '/tools/plugin-guide', Icon: Puzzle, zh: '外部 Mod 接入指南', en: 'Plugin SDK Guide', detail: '说明如何将外部优化 Mod / 插件挂载至功能中心 v2', english: 'How external mods integrate with XingShu Center v2' },
    ],
  },
];

export function LauncherTools() {
  const zh = useTranslation().locale === 'zh-CN';
  const { pinnedTools, isPinned, togglePin } = usePinnedTopTools();
  const [pinNotice, setPinNotice] = useState('');
  let stagger = 0;

  return (
    <div className="launcher-catalog pcl-catalog-page">
      <div className="pcl-page-header">
        <div>
          <h1>{zh ? '工具库' : 'Tools'}</h1>
        </div>
        <div className="pcl-tools-pin-status">
          <Pin size={13} />
          <span>
            {zh ? '顶部栏位快捷固定' : 'Top Bar Shortcuts'}:{' '}
            <strong>
              {pinnedTools.length} / {MAX_PINNED_TOP_TOOLS}
            </strong>
          </span>
        </div>
      </div>
      {pinNotice && (
        <div className="launcher-banner is-warning" style={{ marginBottom: 14 }}>
          {pinNotice}
        </div>
      )}

      <div className="pcl-catalog-groups">
        {toolGroups.map((group, groupIdx) => {
          const GroupIcon = group.Icon;
          return (
            <section
              key={group.key}
              className="pcl-card pcl-catalog-card"
              style={{ '--card-index': groupIdx } as React.CSSProperties}
            >
              <header className="pcl-card-head">
                <div className="pcl-card-title-group">
                  <span className="pcl-card-icon">
                    <GroupIcon size={16} />
                  </span>
                  <div>
                    <h2>{zh ? group.zh : group.en}</h2>
                    <p>{zh ? group.descZh : group.descEn}</p>
                  </div>
                </div>
                <span className="pcl-count-chip">{group.items.length} {zh ? '项' : 'items'}</span>
              </header>

              <div className="pcl-tool-grid">
                {group.items.map(({ to, Icon, zh: name, en, detail, english }) => {
                  const tileIdx = stagger++;
                  const pinMeta = findToolByPath(to);
                  const pinned = pinMeta ? isPinned(pinMeta.key) : false;
                  return (
                    <Link
                      key={to}
                      className="pcl-tool-tile"
                      to={to}
                      style={{ '--stagger-index': tileIdx } as React.CSSProperties}
                    >
                      <div className="pcl-tool-tile-head">
                        <span className="pcl-tool-tile-icon">
                          <Icon size={17} />
                        </span>
                        <strong>{zh ? name : en}</strong>
                        {pinMeta && (
                          <button
                            type="button"
                            className={`pcl-tool-tile-pin${pinned ? ' is-pinned' : ''}`}
                            title={
                              pinned
                                ? zh
                                  ? '取消固定到顶部栏位'
                                  : 'Unpin from top bar'
                                : zh
                                  ? `固定到顶部栏位（最多 ${MAX_PINNED_TOP_TOOLS} 个）`
                                  : `Pin to top bar (max ${MAX_PINNED_TOP_TOOLS})`
                            }
                            onClick={(e) => {
                              e.preventDefault();
                              e.stopPropagation();
                              const res = togglePin(pinMeta.key);
                              if (res.limitReached) {
                                setPinNotice(
                                  zh
                                    ? `顶部栏位最多固定 ${MAX_PINNED_TOP_TOOLS} 个工具，请先取消其中一个再添加。`
                                    : `Up to ${MAX_PINNED_TOP_TOOLS} shortcuts can be pinned to the top bar.`,
                                );
                              } else {
                                setPinNotice('');
                              }
                            }}
                          >
                            {pinned ? <PinOff size={13} /> : <Pin size={13} />}
                          </button>
                        )}
                        <ArrowUpRight size={14} className="pcl-tool-tile-arrow" />
                      </div>
                      <p>{zh ? detail : english}</p>
                    </Link>
                  );
                })}
              </div>
            </section>
          );
        })}
      </div>
    </div>
  );
}

type ModRow = {
  id: string;
  name: string;
  description: string;
  installed: boolean;
  disabled?: boolean;
  managed: boolean;
  available: boolean;
};
type ModCatalog = { modules: ModRow[]; ready: boolean };

type RailSection = 'installed' | 'discover' | 'local' | 'inspect';
type SourceFilter = 'all' | 'official' | 'workshop' | 'dropped';
type InstalledFilter = 'all' | 'updatable' | 'enabled' | 'disabled' | 'official' | 'community';
type StatusFilter = 'all' | 'updatable' | 'installed' | 'available';
type SortMode = 'recommended' | 'downloads' | 'reactions' | 'name' | 'size_asc' | 'size_desc';

interface InspirationCredit {
  author: string;
  repoName: string;
  url: string;
}

const INSPIRATION_CREDITS: Record<string, InspirationCredit> = {
  'monster-route': {
    author: '一路走来 (Glyceryl6)',
    repoName: 'AstralParty-MonsterRoutePreview-Cesium',
    url: 'https://github.com/Glyceryl6/AstralParty-MonsterRoutePreview-Cesium.git',
  },
  'monster-action': {
    author: '一路走来 (Glyceryl6)',
    repoName: 'AstralParty-MonsterRoutePreview-Cesium',
    url: 'https://github.com/Glyceryl6/AstralParty-MonsterRoutePreview-Cesium.git',
  },
  'hand-organizer': {
    author: '一路走来 (Glyceryl6)',
    repoName: 'AstralParty-MonsterRoutePreview-Cesium',
    url: 'https://github.com/Glyceryl6/AstralParty-MonsterRoutePreview-Cesium.git',
  },
};

function resolveInspirationCredit(item: { id: string; slug: string }): InspirationCredit | null {
  const candidates = [item.id, item.slug];
  for (const raw of candidates) {
    const clean = (raw || '').replace(/^xingshu\.launcher\./, '').trim().toLowerCase();
    if (INSPIRATION_CREDITS[clean]) return INSPIRATION_CREDITS[clean];
  }
  return null;
}

interface UnifiedModItem {
  key: string;
  sourceKind: 'official' | 'workshop' | 'dropped';
  officialMod?: ModRow;
  workshopItem?: WorkshopModItem;
  localState?: WorkshopLocalItemState;
  droppedRecord?: DroppedModRecord;
  id: string;
  slug: string;
  name: string;
  author: string;
  category: Exclude<WorkshopCategory, 'all'> | string;
  secondaryCategories?: string[];
  categoryLabel: string;
  installKind: string;
  containsCode?: boolean;
  dllFiles?: WorkshopModItem['dllFiles'];
  description: string;
  tags: string[];
  platforms: string[];
  version: string;
  versionCount?: number;
  platformLabels?: string[];
  versions?: WorkshopModItem['versions'];
  sizeBytes: number;
  sha256: string;
  targets: string[];
  targetInfo: string;
  previewUrl?: string | null;
  externalUrl?: string | null;
  downloadUrl?: string | null;
  downloadable: boolean;
  installed: boolean;
  downloaded: boolean;
  enabled: boolean;
  disabled: boolean;
  canToggle: boolean;
  canLocalOfficialToggle: boolean;
  canDirectWorkshopInstall: boolean;
  isFrameworkFreeNative?: boolean;
  hasUpdate: boolean;
  installedVersion?: string;
  needsAdaptation?: boolean;
  adaptationReason?: string | null;
}

const WORKSHOP_CACHE_TTL_MS = 60_000;
let cachedWorkshopItems: WorkshopModItem[] | null = null;
let cachedWorkshopAt = 0;

export function LauncherMods() {
  const zh = useTranslation().locale === 'zh-CN';
  const { theme } = useLauncherTheme();
  const target = useExtensionTarget();
  const installationId = target.selected?.id ?? '';
  const location = useLocation();
  const navigate = useNavigate();
  const [droppedPaths] = usePendingDroppedModPaths();
  const [pendingDeepLinkMod, setPendingDeepLinkMod] = useState<{ modRef: string; version?: string } | null>(null);
  const [deepLinkVersionByKey, setDeepLinkVersionByKey] = useState<Record<string, string>>({});
  const deepLinkFetchingRef = useRef<string>('');

  const [railSection, setRailSection] = useState<RailSection>('installed');
  const [installedFilter, setInstalledFilter] = useState<InstalledFilter>('all');
  const [installedQuery, setInstalledQuery] = useState('');

  // Discover filter state
  const [categoryFilter, setCategoryFilter] = useState<WorkshopCategory>('all');
  const [sourceFilter, setSourceFilter] = useState<SourceFilter>('all');
  const [statusFilter, setStatusFilter] = useState<StatusFilter>('all');
  const [sortMode, setSortMode] = useState<SortMode>('recommended');
  const [discoverLayout, setDiscoverLayout] = useState<'grid' | 'list'>(() => {
    try {
      const saved = window.localStorage.getItem('xingshu.launcher.discoverLayout');
      return saved === 'list' ? 'list' : 'grid';
    } catch {
      return 'grid';
    }
  });
  const [tagFilter, setTagFilter] = useState<string>('');
  const [searchInput, setSearchInput] = useState('');

  const handleSetDiscoverLayout = (next: 'grid' | 'list') => {
    setDiscoverLayout(next);
    try {
      window.localStorage.setItem('xingshu.launcher.discoverLayout', next);
    } catch {
      // ignore storage errors
    }
  };

  // Folder drawer toggle inside left rail
  const [folderEditorOpen, setFolderEditorOpen] = useState(false);
  const [peAndroidMode, setPeAndroidMode] = useState(() => {
    try {
      return window.localStorage.getItem('extensions.modsChannel') === 'ANDROID_PE';
    } catch {
      return false;
    }
  });

  // Data state
  const [catalog, setCatalog] = useState<ModCatalog>();
  const [currentInst, setCurrentInst] = useState('');
  const [workshopItems, setWorkshopItems] = useState<WorkshopModItem[]>(() => cachedWorkshopItems ?? []);
  const [workshopLoading, setWorkshopLoading] = useState(() => !cachedWorkshopItems);
  const [workshopError, setWorkshopError] = useState('');
  const [localStates, setLocalStates] = useState<Record<string, WorkshopLocalItemState>>({});
  const [droppedRecords, setDroppedRecords] = useState<DroppedModRecord[]>([]);
  const [failedPreviews, setFailedPreviews] = useState<Record<string, boolean>>({});

  // Action & feedback state
  const [disk, setDisk] = useState<LauncherDiskState>();
  const [conflictReport, setConflictReport] = useState<ConflictInspectReport | null>(null);
  const [checkingConflict, setCheckingConflict] = useState(false);
  const [componentProgress, setComponentProgress] = useState<{
    channel: string;
    stage: string;
    downloadedBytes: number;
    totalBytes: number;
    percent: number;
    detail: string;
  } | null>(null);
  const busyRef = useRef(false);
  const forceCoreRefreshRef = useRef(false);
  const [pendingKey, setPendingKey] = useState('');
  const [installProgress, setInstallProgress] = useState<{
    modId: string;
    stage: string;
    downloadedBytes: number;
    totalBytes: number;
    percent: number;
    detail: string;
  } | null>(null);
  const [error, setError] = useState('');
  const [conflictRetryItem, setConflictRetryItem] = useState<UnifiedModItem | null>(null);
  const [codeInstallConfirm, setCodeInstallConfirm] = useState<{
    item: UnifiedModItem;
    skipConflicts: boolean;
    replaceExisting: boolean;
  } | null>(null);
  const [notice, setNotice] = useState<{ kind: 'success' | 'error' | 'info'; text: string } | null>(null);
  const [nativeAntiCensor, setNativeAntiCensor] = useState<{
    platform: string;
    mode: string;
    supported: boolean;
    enabled: boolean;
    fileExists: boolean;
    filePath: string;
    requiresCore: boolean;
    nativeDefaultUncensored: boolean;
  } | null>(null);
  const [antiCensorBusy, setAntiCensorBusy] = useState(false);
  const [revision, setRevision] = useState(0);
  const [detailKey, setDetailKey] = useState<string | null>(null);
  const [detailFull, setDetailFull] = useState<WorkshopModItem | null>(null);
  const [detailLoading, setDetailLoading] = useState(false);
  const [lightboxImage, setLightboxImage] = useState<{ url: string; caption?: string } | null>(null);
  const localReady = Boolean(installationId) && currentInst === installationId;

  useEffect(() => {
    let active = true;
    const forceRefresh = forceCoreRefreshRef.current;
    forceCoreRefreshRef.current = false;
    setError('');
    void Promise.allSettled([
      invoke<ModCatalog>('launcher_mods', { installationId: installationId || null }),
      installationId
        ? invoke<LauncherDiskState>('launcher_check', { installationId, forceRefresh })
        : Promise.resolve(undefined),
      installationId
        ? api.workshopListLocalState(installationId)
        : Promise.resolve([] as WorkshopLocalItemState[]),
      installationId
        ? api.listDroppedMods(installationId)
        : Promise.resolve([] as DroppedModRecord[]),
      isTauriRuntime()
        ? invoke<{
            platform: string;
            mode: string;
            supported: boolean;
            enabled: boolean;
            fileExists: boolean;
            filePath: string;
            requiresCore: boolean;
            nativeDefaultUncensored: boolean;
          }>('launcher_get_native_anti_censor', {
            installationId: installationId || null,
            platform: target.channel || null,
          })
        : Promise.resolve(null),
    ]).then(([modCat, diskRes, localList, droppedList, antiCensorRes]) => {
      if (!active) return;
      const states = localList.status === 'fulfilled' ? localList.value.filter((entry) => entry.canRestore) : [];
      setCatalog(modCat.status === 'fulfilled' ? modCat.value : undefined);
      setDisk(diskRes.status === 'fulfilled' ? diskRes.value : undefined);
      setLocalStates(Object.fromEntries([
        ...states.filter((state) => state.source === 'library'),
        ...states.filter((state) => state.source !== 'library'),
      ].map((entry) => [entry.modId, entry])));
      setDroppedRecords(droppedList.status === 'fulfilled' ? droppedList.value : []);
      if (antiCensorRes.status === 'fulfilled') {
        setNativeAntiCensor(antiCensorRes.value);
      }
      setCurrentInst(installationId);
      const failure = [modCat, diskRes, localList, droppedList].find((result) => result.status === 'rejected');
      if (failure?.status === 'rejected') setError(errorMessage(failure.reason));
    });
    return () => { active = false; };
  }, [installationId, target.channel, revision]);

  useEffect(() => {
    if (!isTauriRuntime()) return;
    let active = true;
    let unlisten: (() => void) | undefined;
    void listen<{
      channel: string;
      stage: string;
      downloadedBytes: number;
      totalBytes: number;
      percent: number;
      detail: string;
    }>('xingshu:component-install-progress', ({ payload }) => {
      if (!active || !payload) return;
      setComponentProgress(payload);
    }).then((fn) => {
      if (!active) fn();
      else unlisten = fn;
    });
    return () => {
      active = false;
      if (unlisten) unlisten();
    };
  }, []);

  useEffect(() => {
    const query = new URLSearchParams(location.search);
    const section = query.get('section');
    if (section === 'inspect' || section === 'local' || section === 'installed' || section === 'discover') {
      setRailSection(section);
    }
    const openMod = (query.get('openMod') || '').trim();
    const openVer = (query.get('openVer') || '').trim();
    if (openMod && /^[A-Za-z0-9._-]{1,120}$/.test(openMod) && !openMod.includes('..')) {
      setPeAndroidMode(false);
      setRailSection('discover');
      deepLinkFetchingRef.current = '';
      setPendingDeepLinkMod({ modRef: openMod, version: openVer || undefined });
      return;
    }
    const module = query.get('module');
    if (module && /^[a-z0-9-]{2,64}$/.test(module)) {
      setDetailKey(`xingshu.launcher.${module}`);
    }
  }, [location.key, location.search]);

  useEffect(() => {
    if (droppedPaths.length) {
      setDetailKey(null);
      setRailSection('inspect');
    }
  }, [droppedPaths]);

  useEffect(() => {
    if (revision === 0 && cachedWorkshopItems && Date.now() - cachedWorkshopAt < WORKSHOP_CACHE_TTL_MS) {
      setWorkshopItems(cachedWorkshopItems);
      setWorkshopLoading(false);
      setWorkshopError('');
      return;
    }
    const controller = new AbortController();
    if (!cachedWorkshopItems) setWorkshopLoading(true);
    setWorkshopError('');
    void fetchWorkshopMods('all', '', controller.signal)
      .then(({ items }) => {
        if (!controller.signal.aborted) {
          cachedWorkshopItems = items;
          cachedWorkshopAt = Date.now();
          setWorkshopItems(items);
        }
      })
      .catch((issue) => {
        if (!controller.signal.aborted) setWorkshopError(errorMessage(issue));
      })
      .finally(() => {
        if (!controller.signal.aborted) setWorkshopLoading(false);
      });
    return () => controller.abort();
  }, [revision]);

  useEffect(() => {
    if (!detailKey) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key !== 'Escape') return;
      if (lightboxImage) {
        setLightboxImage(null);
        return;
      }
      if (document.querySelector('.xp-modal-backdrop, .mr-emote-popover')) {
        return;
      }
      setDetailKey(null);
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [detailKey, lightboxImage]);

  useEffect(() => {
    if (!isTauriRuntime() || !installationId) {
      if (!busyRef.current) {
        setPendingKey('');
        setInstallProgress(null);
      }
      return;
    }
    let active = true;
    void api.workshopActiveInstallProgress(installationId).then((prog) => {
      if (!active) return;
      if (prog) {
        busyRef.current = true;
        setPendingKey(prog.modId);
        setInstallProgress({
          modId: prog.modId,
          stage: prog.stage,
          downloadedBytes: prog.downloadedBytes,
          totalBytes: prog.totalBytes,
          percent: prog.percent,
          detail: prog.detail,
        });
      } else if (!busyRef.current) {
        setPendingKey('');
        setInstallProgress(null);
      }
    });
    return () => {
      active = false;
    };
  }, [installationId]);

  useEffect(() => {
    if (!isTauriRuntime()) return;
    let active = true;
    let unlisten: (() => void) | undefined;
    void listen('xingshu:modules-changed', () => {
      if (active) setRevision((v) => v + 1);
    }).then((fn) => {
      if (!active) fn();
      else unlisten = fn;
    });
    return () => {
      active = false;
      if (unlisten) unlisten();
    };
  }, []);

  useEffect(() => {
    if (!isTauriRuntime()) return;
    let active = true;
    let unlisten: (() => void) | undefined;
    void listen<{
      modId: string;
      stage: string;
      downloadedBytes: number;
      totalBytes: number;
      percent: number;
      detail: string;
    }>('xingshu:mod-install-progress', ({ payload }) => {
      if (!active || !payload) return;
      if (payload.stage === 'done' || payload.stage === 'error') {
        busyRef.current = false;
        setPendingKey('');
        setInstallProgress(null);
        if (payload.stage === 'done') {
          setRevision((v) => v + 1);
        }
        return;
      }
      busyRef.current = true;
      setPendingKey((prev) => prev || payload.modId);
      setInstallProgress((prev) => {
        if (
          prev
          && prev.modId === payload.modId
          && prev.stage === 'downloading'
          && payload.stage === 'downloading'
        ) {
          return {
            ...payload,
            downloadedBytes: Math.max(prev.downloadedBytes, payload.downloadedBytes),
            percent: Math.max(prev.percent, payload.percent),
          };
        }
        return payload;
      });
    }).then((fn) => {
      if (!active) fn();
      else unlisten = fn;
    });
    return () => {
      active = false;
      if (unlisten) unlisten();
    };
  }, []);

  const unifiedItems = useMemo<UnifiedModItem[]>(() => {
    const wsMap = new Map<string, WorkshopModItem>();
    for (const item of workshopItems) {
      wsMap.set(item.id, item);
    }

    const list: UnifiedModItem[] = [];
    const states: Record<string, WorkshopLocalItemState> = localReady ? localStates : {};
    const linkedDrops = new Set(Object.values(states).map((state) => state.linkedDropId).filter(Boolean));
    const mergedWorkshopIds = new Set<string>();

    const rawBaseModules: ModRow[] = localReady && catalog?.modules?.length
      ? catalog.modules
      : officialModules.map((mod) => ({ ...mod, installed: false, managed: false, available: false }));
    const baseModules = rawBaseModules.filter((m) => !RETIRED_BUILTIN_OFFICIAL_SLUGS.has(m.id));
    const seenSlugs = new Set(baseModules.map((m) => m.id));
    const modules: ModRow[] = [...baseModules];
    for (const wsItem of wsMap.values()) {
      if (!wsItem.id.startsWith('xingshu.launcher.')) continue;
      const slug = wsItem.id.slice('xingshu.launcher.'.length);
      if (!slug || seenSlugs.has(slug) || RETIRED_BUILTIN_OFFICIAL_SLUGS.has(slug)) continue;
      seenSlugs.add(slug);
      modules.push({
        id: slug,
        name: wsItem.name,
        description: wsItem.description,
        installed: false,
        managed: false,
        available: localReady && catalog?.modules?.some((m) => m.available) ? true : false,
      });
    }
    if (!seenSlugs.has('original-artwork')) {
      seenSlugs.add('original-artwork');
      modules.push({
        id: 'original-artwork',
        name: zh ? '原版立绘反和谐' : 'Original Artwork (Anti-Censor)',
        description: zh
          ? '不依赖星枢核心框架，直接读写游戏原生配置（Temp/bootstrap.apc / SaveFile.es3）；在外面开启后，纯净启动游戏即自动显示原版立绘与卡牌。'
          : 'Writes native game config (Temp/bootstrap.apc / SaveFile.es3) directly without installing the XingShu core plugin; takes effect automatically on launch.',
        installed: Boolean(nativeAntiCensor?.enabled),
        managed: true,
        available: Boolean(nativeAntiCensor?.supported ?? true),
      });
    }
    for (const mod of modules) {
      const wsId = `xingshu.launcher.${mod.id}`;
      const ws = wsMap.get(wsId);
      mergedWorkshopIds.add(wsId);
      const localState = states[wsId];
      const visual = getLauncherModuleMeta(mod.id);
      if (mod.id === 'original-artwork') {
        const isNativeEnabled = nativeAntiCensor ? Boolean(nativeAntiCensor.enabled) : Boolean(mod.installed);
        const isNativeSupported = nativeAntiCensor ? Boolean(nativeAntiCensor.supported) : true;
        const isSteamNative = nativeAntiCensor?.mode === 'steam_native' || target.channel.startsWith('STEAM');
        const nativeDesc = isSteamNative
          ? zh
            ? 'Steam 渠道默认即为原版立绘，不依赖星枢核心框架，直接同步游戏原生配置（Temp/SaveFile.es3），在外面开启即可自动生效。'
            : 'Steam defaults to original artwork. Syncs native SaveFile.es3 directly without requiring the XingShu core plugin.'
          : zh
            ? '不依赖星枢核心框架，直接读写游戏原生配置（Temp/bootstrap.apc）并解锁设置内官方「直播模式」开关；开启后纯净启动游戏即可自动反和谐且局内随时切换。'
            : 'Writes native game config (Temp/bootstrap.apc) and unlocks the official in-game Live Mode switch without installing the XingShu core plugin.';
        list.push({
          key: wsId,
          sourceKind: 'official',
          officialMod: {
            ...mod,
            installed: isNativeEnabled,
            disabled: false,
            managed: true,
            available: isNativeSupported,
          },
          workshopItem: ws,
          localState: undefined,
          id: wsId,
          slug: mod.id,
          name: zh ? '原版立绘反和谐' : 'Original Artwork (Anti-Censor)',
          author: ws?.author || (zh ? '星枢官方' : 'XingShu Official'),
          category: 'optimization',
          categoryLabel: zh ? '功能优化' : 'Optimization',
          installKind: 'native_config',
          description: nativeDesc,
          tags: [
            zh ? visual.groupZh : visual.groupEn,
            zh ? '免框架' : 'No Core',
            zh ? '官方模块' : 'Official',
            isSteamNative ? 'SaveFile.es3' : 'bootstrap.apc',
          ],
          platforms: ['STEAM_CN', 'TAPTAP', 'BILIBILI', 'WEGAME', 'ANDROID_CN'],
          version: ws?.version || '1.0.0',
          versionCount: ws?.versionCount ?? 1,
          platformLabels: ws?.platformLabels,
          versions: ws?.versions,
          sizeBytes: 0,
          sha256: '',
          targets: [isSteamNative ? 'Temp/SaveFile.es3' : 'Temp/bootstrap.apc'],
          targetInfo: nativeAntiCensor?.filePath || (isSteamNative ? 'Temp/SaveFile.es3' : 'Temp/bootstrap.apc'),
          previewUrl: ws?.previewUrl || null,
          externalUrl: ws?.externalUrl || null,
          downloadUrl: null,
          downloadable: false,
          installed: isNativeEnabled,
          downloaded: false,
          enabled: isNativeEnabled,
          disabled: false,
          canToggle: isTauriRuntime() && isNativeSupported,
          canLocalOfficialToggle: false,
          canDirectWorkshopInstall: false,
          isFrameworkFreeNative: true,
          hasUpdate: false,
        });
        continue;
      }
      const isDisabled = Boolean(mod.disabled) || localState?.phase === 'disabled';
      const isInstalled = mod.installed || Boolean(localState?.canRestore);
      const isEnabled = mod.installed ? !mod.disabled : localState?.phase === 'installed';
      const canLocalInstall = localReady && !isInstalled && mod.available;

      list.push({
        key: wsId,
        sourceKind: 'official',
        officialMod: mod,
        workshopItem: ws,
        localState,
        id: wsId,
        slug: mod.id,
        name: mod.name,
        author: ws?.author || (zh ? '星枢官方' : 'XingShu Official'),
        category: 'optimization',
        categoryLabel: zh ? '功能优化' : 'Optimization',
        installKind: 'xspkg',
        description: ws?.description || mod.description,
        tags: ws?.tags?.length ? ws.tags : [zh ? visual.groupZh : visual.groupEn, zh ? '官方模块' : 'Official', '.xspkg'],
        platforms: ws?.platforms?.length ? ws.platforms : ['STEAM_CN', 'TAPTAP', 'BILIBILI', 'WEGAME', 'ANDROID_CN'],
        version: ws?.version || '1.0.0',
        versionCount: ws?.versionCount ?? 1,
        platformLabels: ws?.platformLabels,
        versions: ws?.versions,
        sizeBytes: ws?.sizeBytes ?? 0,
        sha256: ws?.sha256 || '',
        targets: ws?.targets?.length ? ws.targets : [`xingshu/plugins/${wsId}.module`],
        targetInfo: ws?.targetInfo || `xingshu/plugins/${wsId}.module`,
        previewUrl: ws?.previewUrl || null,
        externalUrl: ws?.externalUrl || null,
        downloadUrl: ws?.downloadUrl || null,
        downloadable: Boolean(ws?.downloadable),
        installed: isInstalled,
        downloaded: isInstalled || localState?.phase === 'downloaded',
        enabled: isEnabled,
        disabled: isDisabled,
        canToggle: localReady && (mod.installed || localState?.phase === 'installed' || localState?.phase === 'disabled'),
        canLocalOfficialToggle: canLocalInstall,
        canDirectWorkshopInstall: false,
        hasUpdate: false,
      });
    }

    for (const id of new Set([...wsMap.keys(), ...Object.keys(states)])) {
      if (mergedWorkshopIds.has(id) || id.startsWith('xingshu.launcher.')) continue;
      if (RETIRED_BUILTIN_OFFICIAL_SLUGS.has(normalizeModuleSlug(id))) continue;
      const ws = wsMap.get(id);
      const localState = states[id];
      const phase = localState?.phase;
      const isInstalled = phase === 'installed' || phase === 'disabled' || phase === 'prepared';
      const library = localState?.source === 'library';
      const updateInfo = detectWorkshopModUpdate(localState, ws);

      list.push({
        key: id,
        sourceKind: library ? 'dropped' : 'workshop',
        workshopItem: ws,
        localState,
        id,
        slug: ws?.slug || normalizeModuleSlug(id),
        name: ws?.name || localState?.name || id,
        author: ws?.author || (library ? (zh ? '本地模组库' : 'Local library') : (zh ? '社区工坊' : 'Workshop')),
        category: ws?.category || 'optimization',
        secondaryCategories: ws?.secondaryCategories,
        categoryLabel: ws?.categoryLabel || (zh ? '本地记录' : 'Local record'),
        installKind: ws?.installKind || localState?.installKind || '',
        containsCode: Boolean(ws?.containsCode || (ws?.dllFiles && ws.dllFiles.length > 0)),
        dllFiles: ws?.dllFiles,
        description: ws?.description || (library ? (zh ? '来自本地模组库' : 'From the local mod library') : (zh ? '来自已保存的工坊记录' : 'From saved workshop records')),
        tags: ws?.tags || [],
        platforms: ws?.platforms || (target.selected ? [target.selected.platform] : []),
        version: ws?.version || ws?.gameVersion || '',
        versionCount: ws?.versionCount,
        platformLabels: ws?.platformLabels,
        versions: ws?.versions,
        sizeBytes: ws?.sizeBytes || 0,
        sha256: ws?.sha256 || '',
        targets: ws?.targets || [],
        targetInfo: ws?.targetInfo || '',
        previewUrl: ws?.previewUrl || null,
        externalUrl: ws?.externalUrl || null,
        downloadUrl: ws?.downloadUrl || null,
        downloadable: Boolean(ws?.downloadable),
        installed: isInstalled,
        downloaded: isInstalled || phase === 'downloaded',
        enabled: phase === 'installed',
        disabled: phase === 'disabled',
        canToggle: localReady && (phase === 'installed' || phase === 'disabled' || (phase === 'downloaded' && Boolean(localState?.downloadedPath))),
        canLocalOfficialToggle: false,
        canDirectWorkshopInstall: localReady && Boolean(ws?.downloadable && ws.downloadUrl?.startsWith('/api/workshop/')),
        hasUpdate: updateInfo.hasUpdate,
        installedVersion: updateInfo.installedVersion,
        needsAdaptation: updateInfo.needsAdaptation,
        adaptationReason: updateInfo.adaptationReason,
      });
    }

    for (const dr of localReady ? droppedRecords : []) {
      if (!dr.canRestore || linkedDrops.has(dr.modId)) continue;
      const isDisabled = dr.phase === 'disabled';
      list.push({
        key: `dropped:${dr.modId}`,
        sourceKind: 'dropped',
        droppedRecord: dr,
        id: dr.modId,
        slug: dr.modId,
        name: dr.name,
        author: zh ? '本地导入' : 'Local Drop',
        category: dr.sourceKind === 'xspkg' ? 'optimization' : 'card',
        categoryLabel: zh ? '本地安装包' : 'Local Package',
        installKind: dr.sourceKind === 'xspkg' ? 'xspkg' : 'bundle_mod',
        description:
          dr.sourceKind === 'xspkg'
            ? zh
              ? `.xspkg 扩展包（已写入 ${Math.max(dr.fileCount, (dr.targets || []).length)} 个目标资产，支持随时无损开关与还原）`
              : `Local .xspkg package (${Math.max(dr.fileCount, (dr.targets || []).length)} targets, lossless toggle ready)`
            : zh
              ? `本地导入替换资源（${dr.fileCount} 个目标资产，支持随时无损开关与还原）`
              : `Locally imported mod (${dr.fileCount} target assets, lossless toggle ready)`,
        tags: [zh ? '本地导入' : 'Local', dr.sourceKind],
        platforms: ['STEAM_CN', 'TAPTAP', 'BILIBILI', 'WEGAME'],
        version: 'Local',
        sizeBytes: 0,
        sha256: '',
        targets: dr.targets || [],
        targetInfo: (dr.targets || []).slice(0, 3).join(', '),
        previewUrl: null,
        externalUrl: null,
        downloadUrl: null,
        downloadable: false,
        installed: true,
        downloaded: true,
        enabled: dr.phase === 'installed',
        disabled: isDisabled,
        canToggle: dr.phase === 'installed' || dr.phase === 'disabled',
        canLocalOfficialToggle: false,
        canDirectWorkshopInstall: false,
        hasUpdate: false,
        needsAdaptation: Boolean(dr.needsAdaptation),
        adaptationReason: dr.adaptationReason ?? null,
      });
    }

    return list;
  }, [catalog?.modules, droppedRecords, localReady, localStates, nativeAntiCensor, target.channel, target.selected, workshopItems, zh]);

  useEffect(() => {
    if (!pendingDeepLinkMod) return;
    const refLower = pendingDeepLinkMod.modRef.toLowerCase();
    const officialPrefixed = refLower.startsWith('xingshu.launcher.')
      ? refLower
      : `xingshu.launcher.${refLower}`;
    const strippedOfficial = refLower.startsWith('xingshu.launcher.')
      ? refLower.slice('xingshu.launcher.'.length)
      : refLower;

    const matched = unifiedItems.find((item) => {
      const candidates = [
        item.id,
        item.slug,
        item.key,
        item.officialMod?.id,
        item.workshopItem?.id,
        item.workshopItem?.slug,
      ]
        .filter(Boolean)
        .map((s) => String(s).trim().toLowerCase());
      return (
        candidates.includes(refLower) ||
        candidates.includes(officialPrefixed) ||
        candidates.includes(strippedOfficial)
      );
    });

    const clearQuery = () => {
      const next = new URLSearchParams(location.search);
      if (next.has('openMod') || next.has('openVer')) {
        next.delete('openMod');
        next.delete('openVer');
        const qs = next.toString();
        navigate(qs ? `${location.pathname}?${qs}` : location.pathname, { replace: true });
      }
    };

    if (matched) {
      setDetailKey(matched.key);
      if (pendingDeepLinkMod.version) {
        setDeepLinkVersionByKey((prev) => ({ ...prev, [matched.key]: pendingDeepLinkMod.version! }));
      }
      setNotice({
        kind: 'info',
        text: zh
          ? pendingDeepLinkMod.version
            ? `已从星枢工坊定位模组「${matched.name}」指定版本（${pendingDeepLinkMod.version}），请核对信息后确认安装。`
            : `已从星枢工坊定位模组「${matched.name}」，请核对信息后确认安装。`
          : pendingDeepLinkMod.version
            ? `Opened "${matched.name}" (${pendingDeepLinkMod.version}) from XingShu Workshop. Please review before installing.`
            : `Opened "${matched.name}" from XingShu Workshop. Please review before installing.`,
      });
      setPendingDeepLinkMod(null);
      clearQuery();
      return;
    }

    if (workshopLoading) return;
    if (deepLinkFetchingRef.current === refLower) return;
    deepLinkFetchingRef.current = refLower;

    let cancelled = false;
    void fetchWorkshopModDetail(pendingDeepLinkMod.modRef)
      .then((detail) => {
        if (cancelled) return;
        setWorkshopItems((prev) => (prev.some((w) => w.id === detail.id) ? prev : [detail, ...prev]));
        cachedWorkshopItems = cachedWorkshopItems
          ? (cachedWorkshopItems.some((w) => w.id === detail.id) ? cachedWorkshopItems : [detail, ...cachedWorkshopItems])
          : [detail];
      })
      .catch(() => {
        if (cancelled) return;
        setSearchInput(pendingDeepLinkMod.modRef);
        setNotice({
          kind: 'error',
          text: zh
            ? `未能直接定位模组「${pendingDeepLinkMod.modRef}」，已填入搜索框供您查找。`
            : `Could not open mod "${pendingDeepLinkMod.modRef}" directly; filled search bar instead.`,
        });
        setPendingDeepLinkMod(null);
        clearQuery();
      });

    return () => {
      cancelled = true;
    };
  }, [location.pathname, location.search, navigate, pendingDeepLinkMod, unifiedItems, workshopLoading, zh]);

  const detailItem = unifiedItems.find((item) => item.key === detailKey);
  const detailWsId = detailItem?.workshopItem?.id || '';

  useEffect(() => {
    setLightboxImage(null);
    if (!detailWsId) {
      setDetailFull(null);
      setDetailLoading(false);
      return;
    }
    const seed = workshopItems.find((w) => w.id === detailWsId) ?? null;
    setDetailFull(seed);
    let cancelled = false;
    setDetailLoading(true);
    void fetchWorkshopModDetail(detailWsId)
      .then((detail) => {
        if (!cancelled) setDetailFull(detail);
      })
      .catch(() => {
        // Keep catalog summary seed when network detail fetch fails
      })
      .finally(() => {
        if (!cancelled) setDetailLoading(false);
      });
    return () => {
      cancelled = true;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [detailKey, detailWsId]);

  const installedItems = useMemo(() => {
    const q = installedQuery.trim().toLowerCase();
    return unifiedItems.filter((item) => {
      if (!item.installed && !item.downloaded) return false;
      if (installedFilter === 'updatable' && !item.hasUpdate) return false;
      if (installedFilter === 'enabled' && !item.enabled) return false;
      if (installedFilter === 'disabled' && !(item.disabled || (item.downloaded && !item.installed))) return false;
      if (installedFilter === 'official' && item.sourceKind !== 'official') return false;
      if (installedFilter === 'community' && item.sourceKind === 'official') return false;
      if (!q) return true;
      const hay = `${item.name} ${item.description} ${item.id} ${item.slug} ${item.author} ${item.tags.join(' ')}`.toLowerCase();
      return hay.includes(q);
    });
  }, [installedFilter, installedQuery, unifiedItems]);

  const updatableCount = useMemo(
    () => unifiedItems.filter((i) => i.hasUpdate).length,
    [unifiedItems],
  );
  const allInstalledCount = useMemo(
    () => unifiedItems.filter((i) => i.installed || i.downloaded).length,
    [unifiedItems],
  );
  const enabledInstalledCount = useMemo(
    () => unifiedItems.filter((i) => i.enabled).length,
    [unifiedItems],
  );
  const disabledInstalledCount = useMemo(
    () => unifiedItems.filter((i) => i.disabled || (i.downloaded && !i.installed)).length,
    [unifiedItems],
  );
  const officialCount = useMemo(
    () => unifiedItems.filter((i) => i.sourceKind === 'official').length,
    [unifiedItems],
  );
  const installedOfficialCount = useMemo(
    () => unifiedItems.filter((i) => (i.installed || i.downloaded) && i.sourceKind === 'official').length,
    [unifiedItems],
  );
  const enabledOfficialCount = useMemo(
    () => unifiedItems.filter((i) => i.enabled && i.sourceKind === 'official').length,
    [unifiedItems],
  );
  const installedCommunityCount = allInstalledCount - installedOfficialCount;

  const filteredDiscoverItems = useMemo(() => {
    const q = searchInput.trim().toLowerCase();
    const list = unifiedItems.filter((item) => {
      if (categoryFilter !== 'all' && item.category !== categoryFilter && !item.secondaryCategories?.includes(categoryFilter)) {
        return false;
      }
      if (sourceFilter !== 'all' && item.sourceKind !== sourceFilter) return false;
      if (statusFilter === 'updatable' && !item.hasUpdate) return false;
      if (statusFilter === 'installed' && !item.installed) return false;
      if (statusFilter === 'available' && item.installed) return false;
      if (tagFilter && !item.tags.some((t) => t === tagFilter)) return false;
      if (q) {
        const hay = `${item.name} ${item.author} ${item.description} ${item.id} ${item.slug} ${item.targetInfo} ${item.tags.join(' ')}`.toLowerCase();
        if (!hay.includes(q)) return false;
      }
      return true;
    });

    if (sortMode === 'downloads') {
      return [...list].sort((a, b) => (b.workshopItem?.downloads ?? 0) - (a.workshopItem?.downloads ?? 0));
    }
    if (sortMode === 'reactions') {
      const rx = (it: UnifiedModItem) =>
        it.workshopItem?.reactionTotal
        ?? it.workshopItem?.reactions?.reduce((s, r) => s + r.count, 0)
        ?? 0;
      return [...list].sort((a, b) => rx(b) - rx(a));
    }
    if (sortMode === 'name') {
      return [...list].sort((a, b) => a.name.localeCompare(b.name, zh ? 'zh-CN' : 'en'));
    }
    if (sortMode === 'size_asc') {
      return [...list].sort((a, b) => (a.sizeBytes || 0) - (b.sizeBytes || 0));
    }
    if (sortMode === 'size_desc') {
      return [...list].sort((a, b) => (b.sizeBytes || 0) - (a.sizeBytes || 0));
    }
    return list;
  }, [categoryFilter, searchInput, sortMode, sourceFilter, statusFilter, tagFilter, unifiedItems, zh]);

  const handleInstall = async (
    item: UnifiedModItem,
    skipConflicts = false,
    replaceExisting = false,
    confirmedCode = false,
  ) => {
    if (!localReady || busyRef.current || pendingKey) return;
    if (!confirmedCode && !item.officialMod && item.containsCode && !item.installed) {
      setCodeInstallConfirm({ item, skipConflicts, replaceExisting });
      return;
    }
    const isUpdating = Boolean(replaceExisting || item.hasUpdate);
    busyRef.current = true;
    let keepBusy = false;
    setPendingKey(item.key);
    setInstallProgress({
      modId: item.id,
      stage: 'fetching_meta',
      downloadedBytes: 0,
      totalBytes: item.sizeBytes || 0,
      percent: 2,
      detail: isUpdating
        ? zh ? `准备更新「${item.name}」…` : `Preparing update for ${item.name}…`
        : zh ? `准备下载并安装「${item.name}」…` : `Preparing ${item.name}…`,
    });
    setError('');
    setConflictRetryItem(null);
    setNotice({
      kind: 'info',
      text: skipConflicts
        ? zh
          ? `正在跳过冲突文件并${isUpdating ? '更新' : '安装'}「${item.name}」…`
          : `${isUpdating ? 'Updating' : 'Installing'} ${item.name} (skipping conflicts)…`
        : isUpdating
          ? zh ? `正在下载并更新「${item.name}」…` : `Updating ${item.name}…`
          : zh ? `正在下载并安装「${item.name}」…` : `Installing ${item.name}…`,
    });
    try {
      if (item.officialMod && item.canLocalOfficialToggle && !item.officialMod.installed) {
        await invoke('launcher_change_mod', {
          installationId,
          modId: item.officialMod.id,
          install: true,
        });
        void reportOfficialModulesInstalled([item.officialMod.id], 'pc').then((rep) => {
          if (!rep?.counts || Object.keys(rep.counts).length === 0) return;
          setWorkshopItems((prev) =>
            prev.map((mod) =>
              typeof rep.counts[mod.id] === 'number'
                ? { ...mod, downloads: rep.counts[mod.id] }
                : mod,
            ),
          );
        });
        setNotice({
          kind: 'success',
          text: zh
            ? `已下载并启用「${item.name}」。${catalog?.ready ? '' : '安装兼容组件后，局内功能会生效。'}`
            : `Installed and enabled ${item.name}.${catalog?.ready ? '' : ' In-game use requires a compatible component.'}`,
        });
      } else if (item.workshopItem && item.canDirectWorkshopInstall) {
        const ws = item.workshopItem;
        const requestedVersionId = deepLinkVersionByKey[item.key];
        const result = await api.workshopDownloadAndInstall({
          installationId,
          modId: ws.id,
          skipConflicts,
          replaceExisting: isUpdating,
          ...(requestedVersionId ? { versionId: requestedVersionId } : {}),
        });
        if (requestedVersionId) {
          setDeepLinkVersionByKey((prev) => {
            const next = { ...prev };
            delete next[item.key];
            return next;
          });
        }
        if (ws.sizeBytes > 0) {
          void reportWorkshopDownloadComplete(ws.id, { bytesReceived: ws.sizeBytes }).then((rep) => {
            if (typeof rep.downloads !== 'number') return;
            setWorkshopItems((prev) =>
              prev.map((mod) => (mod.id === ws.id ? { ...mod, downloads: rep.downloads! } : mod)),
            );
          });
        }
        setNotice({ kind: 'success', text: result.message });
      } else {
        throw new Error(
          zh
            ? '请先在上方安装「星枢官方插件 Mod」后再启用，或检查网络连接。'
            : 'Install the XingShu Official Plugin Mod above first or verify network access.',
        );
      }
      setRevision((v) => v + 1);
    } catch (issue) {
      const msg = errorMessage(issue);
      const code = issue && typeof issue === 'object' && 'code' in issue
        ? String((issue as { code?: unknown }).code || '')
        : '';
      const isInProgress = code === 'MOD_INSTALL_IN_PROGRESS' || msg.includes('正在处理');
      if (isInProgress) {
        keepBusy = true;
        setConflictRetryItem(null);
        setError('');
        setNotice({
          kind: 'info',
          text: zh ? '该模组或当前目录已有下载任务进行中，请等待完成。' : 'A mod install task is already running; please wait.',
        });
        if (installationId) {
          void api.workshopActiveInstallProgress(installationId).then((prog) => {
            if (prog) {
              busyRef.current = true;
              setPendingKey(prog.modId);
              setInstallProgress({
                modId: prog.modId,
                stage: prog.stage,
                downloadedBytes: prog.downloadedBytes,
                totalBytes: prog.totalBytes,
                percent: prog.percent,
                detail: prog.detail,
              });
            } else {
              busyRef.current = false;
              setPendingKey('');
              setInstallProgress(null);
            }
          });
        }
        return;
      }
      const isPluginConflict =
        code === 'PLUGIN_TARGET_CONFLICT'
        || item.workshopItem?.installKind === 'plugin_mod';
      const isModConflict =
        !isPluginConflict
        && (code === 'MOD_TARGET_CONFLICT'
          || msg.includes('目标资源与已启用模组冲突')
          || msg.includes('目标资源由其他模组管理'));
      if (!skipConflicts && isModConflict && item.workshopItem && item.canDirectWorkshopInstall) {
        setNotice(null);
        setConflictRetryItem(item);
        setError(msg);
      } else {
        setConflictRetryItem(null);
        setError('');
        setNotice({ kind: 'error', text: msg });
      }
    } finally {
      if (!keepBusy) {
        busyRef.current = false;
        setPendingKey('');
        setInstallProgress(null);
      }
    }
  };

  const handleToggleNativeAntiCensor = async (nextEnabled: boolean) => {
    if (!isTauriRuntime() || antiCensorBusy || busyRef.current || pendingKey) return;
    setAntiCensorBusy(true);
    setPendingKey('xingshu.launcher.original-artwork');
    setError('');
    try {
      const updated = await invoke<NonNullable<typeof nativeAntiCensor>>('launcher_set_native_anti_censor', {
        installationId: installationId || null,
        platform: target.channel || null,
        enabled: nextEnabled,
      });
      setNativeAntiCensor(updated);
      setNotice({
        kind: 'success',
        text: updated.enabled
          ? zh
            ? '已开启「原版立绘反和谐」并解锁游戏设置内的官方「直播模式」开关（不依赖星枢核心，重进游戏即自动生效）。'
            : 'Original Artwork Anti-Censorship and official Live Mode switch enabled (takes effect on launch).'
          : zh
            ? '已关闭「原版立绘反和谐」（已无损还原游戏原生配置与设置界面，重进游戏生效）。'
            : 'Original Artwork Anti-Censorship disabled.',
      });
      setRevision((v) => v + 1);
    } catch (issue) {
      setNotice({ kind: 'error', text: errorMessage(issue) });
    } finally {
      setAntiCensorBusy(false);
      setPendingKey('');
    }
  };

  const handleRemove = async (item: UnifiedModItem) => {
    if (item.isFrameworkFreeNative) {
      await handleToggleNativeAntiCensor(false);
      return;
    }
    if (!localReady || busyRef.current || pendingKey) return;
    busyRef.current = true;
    setPendingKey(item.key);
    setError('');
    setConflictRetryItem(null);
    try {
      if (item.officialMod?.installed) {
        await invoke('launcher_change_mod', {
          installationId,
          modId: item.officialMod.id,
          install: false,
        });
        setNotice({ kind: 'success', text: zh ? `已移除「${item.name}」。` : `Removed ${item.name}.` });
      } else if (item.droppedRecord?.canRestore) {
        const msg = await api.restoreDroppedMod(installationId, item.droppedRecord.modId);
        setNotice({ kind: 'success', text: msg });
      } else if (item.localState?.canRestore) {
        const msg = await api.workshopRestoreMod(installationId, item.localState.modId);
        setNotice({ kind: 'success', text: msg });
      }
      setRevision((v) => v + 1);
    } catch (issue) {
      const msg = errorMessage(issue);
      const isStaleMismatch =
        (item.droppedRecord?.canRestore || item.localState?.canRestore)
        && (msg.includes('游戏已更新') || msg.includes('外部修改') || msg.includes('指纹已变化') || msg.includes('已停止还原'));
      if (isStaleMismatch) {
        const confirmed = window.confirm(
          zh
            ? `「${item.name}」关联的游戏文件已被游戏更新或外部改动，无法按旧备份覆盖还原。\n\n是否只清理这条失效安装记录和缓存（不会改动当前游戏文件）？`
            : `Files for "${item.name}" were changed by a game update or another tool.\n\nClear only this stale mod record without modifying game files?`,
        );
        if (confirmed) {
          try {
            const cleared = item.droppedRecord?.canRestore
              ? await api.restoreDroppedMod(installationId, item.droppedRecord.modId, true)
              : await api.workshopRestoreMod(installationId, item.localState!.modId, true);
            setNotice({ kind: 'success', text: cleared });
            setRevision((v) => v + 1);
            return;
          } catch (clearErr) {
            setNotice({ kind: 'error', text: errorMessage(clearErr) });
            return;
          }
        }
      }
      setNotice({ kind: 'error', text: msg });
    } finally {
      busyRef.current = false;
      setPendingKey('');
    }
  };

  // 模组方案只管“已安装、能开关”的模组；原版立绘反和谐走的是另一套机制，不纳入方案。
  const presetItems = useMemo(
    () =>
      unifiedItems
        .filter((i) => i.canToggle && !i.isFrameworkFreeNative && (i.enabled || i.disabled))
        .map((i) => ({ key: i.key, name: i.name, enabled: i.enabled })),
    [unifiedItems],
  );

  const handleApplyPreset = async (presetName: string, changes: PresetChange[]) => {
    if (!localReady || busyRef.current || pendingKey || changes.length === 0) return;
    busyRef.current = true;
    setError('');
    setConflictRetryItem(null);
    let done = 0;
    try {
      for (const change of changes) {
        const item = unifiedItems.find((i) => i.key === change.key);
        if (!item || !item.canToggle) continue;
        setPendingKey(item.key);
        if (item.officialMod?.installed) {
          await invoke('launcher_toggle_mod', {
            installationId,
            modId: item.officialMod.id,
            enabled: change.enabled,
          });
        } else if (item.droppedRecord) {
          await api.toggleDroppedMod(installationId, item.droppedRecord.modId, change.enabled);
        } else if (item.localState) {
          await api.workshopToggleMod(installationId, item.localState.modId, change.enabled);
        } else {
          continue;
        }
        done += 1;
      }
      setNotice({
        kind: 'success',
        text: zh
          ? `已切换到方案「${presetName}」，改动了 ${done} 个开关。`
          : `Switched to “${presetName}” (${done} changes).`,
      });
    } catch (issue) {
      setNotice({
        kind: 'error',
        text: zh
          ? `切换方案「${presetName}」时中断，已改动 ${done} 个开关：${errorMessage(issue)}`
          : `Preset “${presetName}” stopped after ${done} changes: ${errorMessage(issue)}`,
      });
    } finally {
      busyRef.current = false;
      setPendingKey('');
      setRevision((v) => v + 1);
    }
  };

  const handleToggleMod = async (item: UnifiedModItem) => {
    if (item.isFrameworkFreeNative) {
      await handleToggleNativeAntiCensor(!item.enabled);
      return;
    }
    if (!localReady || busyRef.current || pendingKey || !item.canToggle) return;
    busyRef.current = true;
    const nextEnabled = !item.enabled;
    setPendingKey(item.key);
    setError('');
    setConflictRetryItem(null);
    try {
      if (item.officialMod?.installed) {
        await invoke('launcher_toggle_mod', {
          installationId,
          modId: item.officialMod.id,
          enabled: nextEnabled,
        });
      } else if (item.droppedRecord) {
        await api.toggleDroppedMod(installationId, item.droppedRecord.modId, nextEnabled);
      } else if (item.localState) {
        await api.workshopToggleMod(installationId, item.localState.modId, nextEnabled);
      }
      setNotice({
        kind: 'success',
        text: nextEnabled
          ? zh
            ? `已开启「${item.name}」。`
            : `Enabled ${item.name}.`
          : zh
            ? `已关闭「${item.name}」，已保留本地缓存。`
            : `Disabled ${item.name} (cached locally).`,
      });
      setRevision((v) => v + 1);
    } catch (issue) {
      const msg = errorMessage(issue);
      const isStaleMismatch =
        (item.droppedRecord?.canRestore || item.localState?.canRestore)
        && (msg.includes('游戏已更新') || msg.includes('外部修改') || msg.includes('指纹已变化') || msg.includes('已停止还原'));
      if (isStaleMismatch) {
        const confirmed = window.confirm(
          zh
            ? `「${item.name}」关联的游戏文件已被游戏更新或外部改动，无法按旧备份覆盖还原。\n\n是否只清理这条失效安装记录和缓存（不会改动当前游戏文件）？`
            : `Files for "${item.name}" were changed by a game update or another tool.\n\nClear only this stale mod record without modifying game files?`,
        );
        if (confirmed) {
          try {
            const cleared = item.droppedRecord?.canRestore
              ? await api.restoreDroppedMod(installationId, item.droppedRecord.modId, true)
              : await api.workshopRestoreMod(installationId, item.localState!.modId, true);
            setNotice({ kind: 'success', text: cleared });
            setRevision((v) => v + 1);
            return;
          } catch (clearErr) {
            setNotice({ kind: 'error', text: errorMessage(clearErr) });
            return;
          }
        }
      }
      setNotice({ kind: 'error', text: msg });
    } finally {
      busyRef.current = false;
      setPendingKey('');
    }
  };

  const handleOpenFolder = async () => {
    if (!installationId) return;
    try {
      await invoke('launcher_open_mods_dir', { installationId });
    } catch (issue) {
      setNotice({ kind: 'error', text: errorMessage(issue) });
    }
  };

  const handleInstallCorePlugin = async (replaceConflicts = false) => {
    if (!localReady || busyRef.current || pendingKey) return;
    busyRef.current = true;
    setPendingKey('xingshu.core.plugin');
    setComponentProgress({
      channel: target.channel,
      stage: 'downloading',
      downloadedBytes: 0,
      totalBytes: 0,
      percent: 4,
      detail: zh ? '准备下载星枢官方插件 Mod…' : 'Preparing XingShu Official Plugin Mod…',
    });
    setError('');
    setNotice({
      kind: 'info',
      text: replaceConflicts
        ? zh ? '正在备份冲突文件并安装「星枢官方插件 Mod」…' : 'Backing up conflicts and installing XingShu Plugin Mod…'
        : zh ? '正在下载并安装「星枢官方插件 Mod」…' : 'Installing XingShu Official Plugin Mod…',
    });
    try {
      const next = await invoke<LauncherDiskState>('launcher_install', {
        installationId,
        replaceConflicts,
      });
      setDisk(next);
      setConflictReport(null);
      setNotice({
        kind: 'success',
        text: zh
          ? `「星枢官方插件 Mod」已安装完成。现在可自由启用下方 ${officialCount} 项星枢功能或使用游戏内开房。`
          : 'XingShu Official Plugin Mod installed cleanly.',
      });
      setRevision((v) => v + 1);
    } catch (issue) {
      const msg = errorMessage(issue);
      const isConflictConfirm = Boolean(
        issue && typeof issue === 'object' && 'code' in issue && (issue as { code?: string }).code === 'CONFLICT_CONFIRM_REQUIRED',
      ) || msg.includes('CONFLICT_CONFIRM_REQUIRED');
      if (isConflictConfirm) {
        try {
          const report = await invoke<ConflictInspectReport>('launcher_inspect_conflicts', { installationId });
          setConflictReport(report);
        } catch {
          // ignore follow-up inspect error; primary message is already set
        }
      }
      setNotice({ kind: 'error', text: msg });
    } finally {
      busyRef.current = false;
      setPendingKey('');
      setComponentProgress(null);
    }
  };

  const handleUninstallCorePlugin = async () => {
    if (!localReady || busyRef.current || pendingKey) return;
    busyRef.current = true;
    setPendingKey('xingshu.core.plugin');
    setComponentProgress({
      channel: target.channel,
      stage: 'installing',
      downloadedBytes: 1,
      totalBytes: 1,
      percent: 40,
      detail: zh ? '正在卸载官方插件并还原为官方原版…' : 'Restoring official vanilla game bundle…',
    });
    setError('');
    setNotice({ kind: 'info', text: zh ? '正在卸载「星枢官方插件 Mod」并还原为官方原版…' : 'Restoring vanilla bundle…' });
    try {
      const next = await invoke<LauncherDiskState>('launcher_restore', { installationId });
      setDisk(next);
      setConflictReport(null);
      setNotice({
        kind: 'success',
        text: zh
          ? '已卸载「星枢官方插件 Mod」并还原为官方原版，现在将以纯净客户端启动游戏。'
          : 'XingShu Official Plugin Mod removed and vanilla bundle restored.',
      });
      setRevision((v) => v + 1);
    } catch (issue) {
      setNotice({ kind: 'error', text: errorMessage(issue) });
    } finally {
      busyRef.current = false;
      setPendingKey('');
      setComponentProgress(null);
    }
  };

  const handleCheckCoreConflict = async () => {
    if (!installationId || checkingConflict) return;
    setCheckingConflict(true);
    setError('');
    try {
      const report = await invoke<ConflictInspectReport>('launcher_inspect_conflicts', { installationId });
      setConflictReport(report);
      setNotice({
        kind: report.hasConflicts ? 'error' : report.targetState === 'updateAvailable' ? 'info' : 'success',
        text: report.summary,
      });
    } catch (issue) {
      setNotice({ kind: 'error', text: errorMessage(issue) });
    } finally {
      setCheckingConflict(false);
    }
  };

  const handleInstallAllOfficialMods = async () => {
    if (!localReady || busyRef.current || pendingKey) return;
    busyRef.current = true;
    const key = 'xingshu.official.batch';
    setPendingKey(key);
    setInstallProgress({
      modId: key,
      stage: 'installing',
      downloadedBytes: 0,
      totalBytes: officialCount,
      percent: 4,
      detail: zh ? `准备安装核心插件与全部 ${officialCount} 项官方模组…` : `Preparing core plugin and all ${officialCount} official modules…`,
    });
    setError('');
    setNotice({ kind: 'info', text: zh ? '正在一键安装全部官方模组…' : 'Installing all official modules…' });
    try {
      const res = await invoke<{
        coreInstalled: boolean;
        installedCount: number;
        enabledCount: number;
        skippedCount: number;
        totalCount: number;
        newlyInstalledIds?: string[];
      }>('launcher_install_all_official_mods', { installationId, includeCore: true });
      const reportIds = Array.isArray(res.newlyInstalledIds) && res.newlyInstalledIds.length > 0
        ? res.newlyInstalledIds
        : [];
      if (reportIds.length > 0) {
        void reportOfficialModulesInstalled(reportIds, 'pc').then((rep) => {
          if (!rep?.counts || Object.keys(rep.counts).length === 0) return;
          setWorkshopItems((prev) =>
            prev.map((mod) =>
              typeof rep.counts[mod.id] === 'number'
                ? { ...mod, downloads: rep.counts[mod.id] }
                : mod,
            ),
          );
        });
      }
      const touched = res.installedCount + res.enabledCount;
      setNotice({
        kind: 'success',
        text: zh
          ? `已完成一键安装（共 ${res.totalCount} 项官方功能：新增 ${res.installedCount} · 启用 ${res.enabledCount} · 原已开启 ${res.skippedCount}${res.coreInstalled ? ' · 含核心插件' : ''}${touched === 0 ? '，全部均已处于开启状态' : ''}）。`
          : `Installed/enabled all ${res.totalCount} official modules.`,
      });
    } catch (issue) {
      setNotice({ kind: 'error', text: errorMessage(issue) });
    } finally {
      busyRef.current = false;
      setPendingKey('');
      setInstallProgress(null);
      setRevision((v) => v + 1);
    }
  };

  const handleUninstallAllOfficialMods = async () => {
    if (!localReady || busyRef.current || pendingKey) return;
    busyRef.current = true;
    const key = 'xingshu.official.batch';
    setPendingKey(key);
    setInstallProgress({
      modId: key,
      stage: 'installing',
      downloadedBytes: 0,
      totalBytes: officialCount,
      percent: 5,
      detail: zh ? '正在一键卸载所有星枢官方功能模组…' : 'Removing all official feature modules…',
    });
    setError('');
    setNotice({ kind: 'info', text: zh ? '正在一键卸载全部官方模组…' : 'Removing all official modules…' });
    try {
      const res = await invoke<{ removedCount: number; totalCount: number }>(
        'launcher_uninstall_all_official_mods',
        { installationId },
      );
      setNotice({
        kind: 'success',
        text: zh
          ? `已卸载 ${res.removedCount} 项官方功能模组；如需还原纯净原版客户端，可点击上方核心插件「卸载并还原原版」。`
          : `Removed ${res.removedCount} official modules.`,
      });
    } catch (issue) {
      setNotice({ kind: 'error', text: errorMessage(issue) });
    } finally {
      busyRef.current = false;
      setPendingKey('');
      setInstallProgress(null);
      setRevision((v) => v + 1);
    }
  };

  const resetDiscoverFilters = () => {
    setCategoryFilter('all');
    setSourceFilter('all');
    setStatusFilter('all');
    setSortMode('recommended');
    setTagFilter('');
    setSearchInput('');
  };

  const selectDiscoverCategory = (cat: WorkshopCategory) => {
    setRailSection('discover');
    setCategoryFilter(cat);
  };

  const handleReactionUpdated = (
    targetId: string,
    next: {
      reactions: NonNullable<WorkshopModItem['reactions']>;
      reactionTotal: number;
      viewerEmoteId: string | null;
      viewerEmoteIds?: string[];
    },
  ) => {
    const nextIds = next.viewerEmoteIds ?? (next.viewerEmoteId ? [next.viewerEmoteId] : []);
    setDetailFull((prev) =>
      prev && prev.id === targetId
        ? {
            ...prev,
            reactions: next.reactions,
            reactionTotal: next.reactionTotal,
            viewerState: {
              following: prev.viewerState?.following ?? false,
              bookmarked: prev.viewerState?.bookmarked ?? false,
              isOwner: prev.viewerState?.isOwner ?? false,
              viewerEmoteId: next.viewerEmoteId,
              viewerEmoteIds: nextIds,
            },
          }
        : prev,
    );
    setWorkshopItems((prev) =>
      prev.map((w) =>
        w.id === targetId
          ? {
              ...w,
              reactions: next.reactions,
              reactionTotal: next.reactionTotal,
              viewerState: w.viewerState
                ? { ...w.viewerState, viewerEmoteId: next.viewerEmoteId, viewerEmoteIds: nextIds }
                : {
                    following: false,
                    bookmarked: false,
                    isOwner: false,
                    viewerEmoteId: next.viewerEmoteId,
                    viewerEmoteIds: nextIds,
                  },
            }
          : w,
      ),
    );
  };

  const renderModBadge = (item: UnifiedModItem, size: 'sm' | 'md' | 'lg' = 'md') => {
    const px = size === 'sm' ? 40 : size === 'lg' ? 64 : 48;
    const iconPx = size === 'sm' ? 19 : size === 'lg' ? 28 : 22;
    const previewSrc =
      item.previewUrl && !failedPreviews[item.key] ? workshopAssetUrl(item.previewUrl) : '';
    const visual =
      item.sourceKind === 'official'
        ? getLauncherModuleMeta(item.slug)
        : getCategoryVisualMeta(item.category);
    const ModIcon = visual.Icon;
    return (
      <div
        className={`pcl-mod-icon-badge is-${size}${previewSrc ? ' has-img' : ''}`}
        style={{
          width: px,
          height: px,
          background: visual.accentBg,
          color: visual.accentFg,
          borderColor: visual.accentBorder,
        }}
        aria-hidden="true"
      >
        <ModIcon size={iconPx} />
        {/* 预览图盖在图标上面，加载完才显示，慢网下不会出现空白方块 */}
        {previewSrc && (
          <img
            key={previewSrc}
            src={previewSrc}
            alt=""
            ref={(el) => {
              if (el?.complete && el.naturalWidth > 0) {
                el.classList.add('is-loaded');
              }
            }}
            onLoad={(event) => event.currentTarget.classList.add('is-loaded')}
            onError={() => setFailedPreviews((prev) => ({ ...prev, [item.key]: true }))}
          />
        )}
      </div>
    );
  };

  const renderToggleSwitch = (item: UnifiedModItem) => {
    const isBusy = pendingKey === item.key || pendingKey === item.id || (Boolean(item.isFrameworkFreeNative) && antiCensorBusy);
    if (item.canToggle) {
      return (
        <button
          type="button"
          role="switch"
          aria-checked={item.enabled}
          aria-label={item.name}
          className={`pcl-mod-switch ${item.enabled ? 'is-on' : 'is-off'}`}
          disabled={Boolean(pendingKey) || antiCensorBusy || (!item.isFrameworkFreeNative && !localReady)}
          onClick={(e) => {
            e.stopPropagation();
            void handleToggleMod(item);
          }}
          title={
            item.isFrameworkFreeNative
              ? item.enabled
                ? zh ? '点击关闭原版立绘反和谐（还原游戏原生配置）' : 'Disable native anti-censorship'
                : zh ? '点击免框架开启原版立绘反和谐（直写游戏原生配置）' : 'Enable native anti-censorship without core plugin'
              : item.enabled
                ? zh ? '点击停用此 Mod（保留本地缓存）' : 'Disable mod'
                : zh ? '点击一键启用此 Mod' : 'Enable mod'
          }
        >
          <span className="pcl-mod-switch-track">
            <span className="pcl-mod-switch-thumb" />
          </span>
          <span className="pcl-mod-switch-text">
            {isBusy
              ? zh ? '切换中' : '…'
              : item.enabled
                ? zh ? '已开启' : 'On'
                : item.installed || item.isFrameworkFreeNative
                  ? zh ? '已关闭' : 'Off'
                  : zh ? '启用' : 'Enable'}
          </span>
        </button>
      );
    }
    return null;
  };

  const activeProgressFor = (item: UnifiedModItem) => {
    if (!installProgress) return null;
    if (pendingKey !== item.key && pendingKey !== item.id) return null;
    if (installProgress.modId !== item.id && installProgress.modId !== item.slug && installProgress.modId !== item.key) {
      return null;
    }
    return installProgress;
  };

  const renderActionButton = (item: UnifiedModItem, compact = false) => {
    const isBusy = pendingKey === item.key || pendingKey === item.id;
    const itemProg = activeProgressFor(item);
    const busyLabel = itemProg
      ? itemProg.stage === 'installing' || itemProg.stage === 'verifying'
        ? zh
          ? `写入中 ${itemProg.percent}%`
          : `Applying ${itemProg.percent}%`
        : zh
          ? `下载中 ${itemProg.percent}%`
          : `Downloading ${itemProg.percent}%`
      : item.hasUpdate
        ? zh
          ? '更新中…'
          : 'Updating…'
        : zh
          ? '安装中…'
          : 'Installing…';
    if (item.isFrameworkFreeNative) {
      return renderToggleSwitch(item);
    }
    if (item.installed || item.downloaded) {
      const canRemove = Boolean(
        item.officialMod?.managed || item.localState?.canRestore || item.droppedRecord?.canRestore,
      );
      return (
        <>
          {item.hasUpdate && item.canDirectWorkshopInstall && (
            <button
              type="button"
              className="btn btn-primary btn-sm pcl-tabular"
              disabled={Boolean(pendingKey) || !installationId}
              onClick={() => void handleInstall(item, false, true)}
            >
              <RefreshCw size={13} />
              <span>
                {isBusy
                  ? busyLabel
                  : compact || !item.version
                    ? zh ? '更新' : 'Update'
                    : zh ? `更新至 v${item.version}` : `Update to v${item.version}`}
              </span>
            </button>
          )}
          {renderToggleSwitch(item)}
          <button
            type="button"
            className={compact ? 'btn btn-secondary btn-sm' : 'pcl-mod-btn-remove'}
            disabled={Boolean(pendingKey) || !localReady || !canRemove}
            onClick={() => void handleRemove(item)}
          >
            <RotateCcw size={13} />
            <span>{isBusy && !item.hasUpdate ? (zh ? '移除中…' : 'Removing…') : zh ? '移除' : 'Remove'}</span>
          </button>
        </>
      );
    }

    if (item.canLocalOfficialToggle || item.canDirectWorkshopInstall) {
      return (
        <button
          type="button"
          className="btn btn-primary btn-sm pcl-tabular"
          disabled={Boolean(pendingKey) || !installationId}
          onClick={() => void handleInstall(item)}
        >
          <Download size={13} />
          <span>{isBusy ? busyLabel : zh ? '下载并开启' : 'Download & Enable'}</span>
        </button>
      );
    }

    if (item.externalUrl) {
      return (
        <button
          type="button"
          className="btn btn-secondary btn-sm"
          onClick={() => void openExternalUrl(item.externalUrl!)}
        >
          <ExternalLink size={13} />
          <span>{zh ? '发布页' : 'Release'}</span>
        </button>
      );
    }

    return (
      <button
        type="button"
        className="btn btn-secondary btn-sm"
        disabled={!installationId}
        onClick={() => setDetailKey(item.key)}
      >
        <Info size={13} />
        <span>{zh ? '查看' : 'Details'}</span>
      </button>
    );
  };

  return (
    <div className="pcl-mods-shell">
      {/* Left Navigation & Channel Target Rail */}
      <aside className="pcl-mods-rail" aria-label={zh ? '模组导航与目录选择' : 'Mod navigation and target'}>
        <div className="pcl-mods-target-box">
          <div className="pcl-mods-target-head">
            <span>{zh ? '游戏目录' : 'Target Folder'}</span>
            <button
              type="button"
              className="pcl-mods-icon-link"
              onClick={() => {
                forceCoreRefreshRef.current = true;
                cachedWorkshopAt = 0;
                void target.refresh(true).then(() => setRevision((v) => v + 1));
              }}
              disabled={target.busy || Boolean(pendingKey)}
              title={zh ? '重新检测目录' : 'Rescan'}
            >
              <RefreshCw size={13} className={target.busy ? 'pcl-spin' : ''} />
            </button>
          </div>
          <select
            aria-label={zh ? '选择游戏渠道' : 'Select edition'}
            value={peAndroidMode ? 'ANDROID_PE' : target.channel}
            disabled={Boolean(pendingKey)}
            onChange={(e) => {
              const next = e.target.value;
              try {
                window.localStorage.setItem('extensions.modsChannel', next);
              } catch {
                // ignore storage errors
              }
              if (next === 'ANDROID_PE') {
                setPeAndroidMode(true);
                setRailSection('installed');
              } else {
                setPeAndroidMode(false);
                target.setChannel(next);
              }
            }}
          >
            {extensionChannels.map(([id, name]) => (
              <option key={id} value={id}>
                {name}
              </option>
            ))}
            <option value="ANDROID_PE">{zh ? 'PE 安卓版（手机直连）' : 'Android PE (Phone)'}</option>
          </select>
          {peAndroidMode ? (
            <p className="pcl-pe-rail-hint">
              {zh
                ? '通过 USB 或无线调试连接手机，可直接安装手机版 APK 与安卓官方核心框架。'
                : 'Connect your Android phone over USB or Wireless ADB to install the APK and core runtime.'}
            </p>
          ) : (
            <>
              <select
                aria-label={zh ? '选择安装目录' : 'Select folder'}
                value={installationId}
                disabled={Boolean(pendingKey) || !target.options.length}
                onChange={(e) => target.select(e.target.value)}
              >
                {!target.options.length && (
                  <option value="">{target.busy ? (zh ? '检测中…' : 'Scanning…') : zh ? '未找到目录' : 'No folder found'}</option>
                )}
                {target.options.map((g) => (
                  <option key={g.id} value={g.id}>
                    {g.install_path}
                  </option>
                ))}
              </select>
              <button
                type="button"
                className="pcl-mods-folder-toggle"
                onClick={() => setFolderEditorOpen((v) => !v)}
              >
                <FolderOpen size={13} />
                <span>{folderEditorOpen ? (zh ? '收起路径输入' : 'Hide path input') : zh ? '手动指定目录' : 'Set custom path'}</span>
              </button>
              {folderEditorOpen && (
                <form
                  className="pcl-mods-path-form"
                  onSubmit={(e) => {
                    e.preventDefault();
                    void target.save().then(() => setFolderEditorOpen(false));
                  }}
                >
                  <input
                    value={target.path}
                    onChange={(e) => target.setPath(e.target.value)}
                    placeholder={zh ? '粘贴游戏文件夹路径' : 'Paste game folder path'}
                  />
                  <button
                    type="submit"
                    className="btn btn-secondary btn-sm"
                    disabled={target.busy || !target.path.trim()}
                  >
                    {zh ? '保存' : 'Save'}
                  </button>
                </form>
              )}
              {target.error && <p className="pcl-mods-rail-err">{target.error}</p>}
            </>
          )}
        </div>

        <nav className="pcl-mods-rail-nav">
          <div className="pcl-rail-group-label">{zh ? '本地管理' : 'Local Manager'}</div>
          <button
            type="button"
            className={`pcl-rail-item ${railSection === 'installed' ? 'is-active' : ''}`}
            onClick={() => setRailSection('installed')}
          >
            <CheckCircle2 size={16} />
            <span>{zh ? '已安装 Mod' : 'Installed Mods'}</span>
            <span className="pcl-rail-badge">{allInstalledCount}</span>
          </button>
          <button
            type="button"
            className={`pcl-rail-item ${railSection === 'local' ? 'is-active' : ''}`}
            onClick={() => setRailSection('local')}
          >
            <Upload size={16} />
            <span>{zh ? '导入与外部 Mod' : 'Import & External'}</span>
          </button>
          <button
            type="button"
            className={`pcl-rail-item ${railSection === 'inspect' ? 'is-active' : ''}`}
            onClick={() => setRailSection('inspect')}
          >
            <ScanSearch size={16} />
            <span>{zh ? '检测本地包' : 'Inspect Local Package'}</span>
          </button>

          <div className="pcl-rail-group-label">{zh ? '探索与筛选' : 'Discover & Filter'}</div>
          <button
            type="button"
            className={`pcl-rail-item ${railSection === 'discover' && categoryFilter === 'all' ? 'is-active' : ''}`}
            onClick={() => selectDiscoverCategory('all')}
          >
            <Blocks size={16} />
            <span>{zh ? '全部模组' : 'All Mods'}</span>
            <span className="pcl-rail-badge">{unifiedItems.length}</span>
          </button>
          {WORKSHOP_CATEGORIES.filter((c) => c.id !== 'all').map((cat) => {
            const CatIcon = getCategoryVisualMeta(cat.id).Icon;
            const catCount = unifiedItems.filter((i) => i.category === cat.id).length;
            return (
              <button
                key={cat.id}
                type="button"
                className={`pcl-rail-item ${railSection === 'discover' && categoryFilter === cat.id ? 'is-active' : ''}`}
                onClick={() => selectDiscoverCategory(cat.id)}
              >
                <CatIcon size={16} />
                <span>{zh ? cat.labelZh : cat.labelEn}</span>
                <span className="pcl-rail-badge">{catCount}</span>
              </button>
            );
          })}
        </nav>

        <div className="pcl-mods-rail-foot">
          <button
            type="button"
            className="pcl-rail-ext-link"
            onClick={() => void openExternalUrl("https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/platform-account?tab=projects")}
          >
            <Plus size={14} />
            <span>{zh ? '发布 Mod 项目' : 'Publish Mod Project'}</span>
          </button>
          <button type="button" className="pcl-rail-ext-link" onClick={() => void openExternalUrl("https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/extensions/creator")}>
            <Paintbrush size={14} />
            <span>{zh ? '创作者投稿入口' : 'Creator Portal'}</span>
          </button>
          <button
            type="button"
            className="pcl-rail-ext-link"
            onClick={() => void openExternalUrl('https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/extensions/mods')}
          >
            <ExternalLink size={14} />
            <span>{zh ? '网页版模组工坊' : 'Web Workshop'}</span>
          </button>
        </div>
      </aside>

      {/* Main Content Area */}
      <div className="pcl-mods-main">
        {peAndroidMode && railSection !== 'discover' ? (
          <PeAndroidModsView zh={zh} />
        ) : (
          <>
        {peAndroidMode && railSection === 'discover' && (
          <div className="pcl-mods-notice is-info" style={{ marginBottom: 12 }}>
            <div className="pcl-mods-notice-top">
              <Info size={15} />
              <span>
                {zh
                  ? '当前已选「PE 安卓版」渠道。点右侧返回手机直连界面安装 APK 与官方核心框架，或下方浏览工坊 Mod。'
                  : 'Android PE mode active. Return to phone link to install APK & core framework, or browse workshop mods below.'}
              </span>
              <button
                type="button"
                className="btn btn-primary btn-sm"
                onClick={() => setRailSection('installed')}
              >
                {zh ? '返回手机直连' : 'Phone Link'}
              </button>
            </div>
          </div>
        )}
        {notice && (
          <div className={`pcl-mods-notice is-${notice.kind} ${pendingKey && installProgress ? 'has-progress' : ''}`} role="status">
            <div className="pcl-mods-notice-top">
              <Info size={15} />
              <span>
                {pendingKey && installProgress
                  ? `${notice.text} ${installProgress.detail}${installProgress.totalBytes > 0 ? ` (${formatModBytes(installProgress.downloadedBytes)} / ${formatModBytes(installProgress.totalBytes)})` : ''}`
                  : notice.text}
              </span>
              {pendingKey && installProgress && (
                <strong className="pcl-mods-notice-pct pcl-tabular">{installProgress.percent}%</strong>
              )}
              <button type="button" onClick={() => setNotice(null)} aria-label={zh ? '关闭提示' : 'Dismiss'}>
                <X size={14} />
              </button>
            </div>
            {pendingKey && installProgress && (
              <div
                className="pcl-progress-track"
                role="progressbar"
                aria-valuemin={0}
                aria-valuemax={100}
                aria-valuenow={installProgress.percent}
              >
                <div className="pcl-progress-fill" style={{ width: `${installProgress.percent}%` }} />
              </div>
            )}
          </div>
        )}

        {error && (
          <div className="pcl-error-banner" role="alert">
            <span>{error}</span>
            <div className="pcl-error-banner-actions">
              {conflictRetryItem && (
                <button
                  type="button"
                  className="btn btn-primary btn-sm"
                  disabled={Boolean(pendingKey) || !localReady}
                  onClick={() => void handleInstall(conflictRetryItem, true, conflictRetryItem.hasUpdate)}
                >
                  <ShieldCheck size={13} />
                  <span>
                    {conflictRetryItem.hasUpdate
                      ? zh ? '跳过冲突文件继续更新' : 'Skip Conflicts & Update'
                      : zh ? '跳过冲突文件继续安装' : 'Skip Conflicts & Install'}
                  </span>
                </button>
              )}
              <button
                type="button"
                className="btn btn-secondary btn-sm"
                onClick={() => {
                  setError('');
                  setConflictRetryItem(null);
                }}
              >
                {zh ? '关闭' : 'Dismiss'}
              </button>
            </div>
          </div>
        )}

        {!peAndroidMode && (railSection === 'installed' || railSection === 'discover') && (
          <div className="pcl-mods-stack" style={{ marginBottom: 14 }}>
            <section className="pcl-card pcl-core-plugin-card">
              <div className="pcl-core-plugin-head">
                <div className="pcl-core-plugin-title">
                  <span className="pcl-card-icon">
                    <ShieldCheck size={16} />
                  </span>
                  <div>
                    <div className="pcl-core-plugin-name-row">
                      <strong>{zh ? '星枢官方插件 Mod（核心框架）' : 'XingShu Official Plugin Mod (Core)'}</strong>
                      <span
                        className={`pcl-core-plugin-badge ${
                          disk?.state === 'installed'
                            ? 'is-installed'
                            : disk?.state === 'updateAvailable'
                              ? 'is-update'
                              : disk?.state === 'incompatible' || disk?.state === 'resourceMissing'
                                ? 'is-warn'
                                : 'is-optional'
                        }`}
                      >
                        {!localReady
                          ? zh ? '待选择游戏目录' : 'Select game folder'
                          : disk?.state === 'installed'
                            ? zh ? `已安装 ${disk.version?.replace(/^1\.0\.0-game-ui-/, '') || ''}` : 'Installed'
                            : disk?.state === 'updateAvailable'
                              ? zh
                                ? `已安装旧版 ${disk.version?.replace(/^1\.0\.0-game-ui-/, '') || ''} · 可升级至 ${disk.availableVersion?.replace(/^1\.0\.0-game-ui-/, '') || ''}`
                                : `Installed ${disk.version?.replace(/^1\.0\.0-game-ui-/, '') || ''} · Update available`
                              : disk?.state === 'installable'
                                ? zh ? '未安装 · 当前纯净启动' : 'Not installed · Vanilla'
                                : disk?.state === 'incompatible'
                                  ? zh ? '资源版本需核对' : 'Version mismatch'
                                  : disk?.state === 'resourceMissing'
                                    ? zh ? '需先启动一次游戏' : 'Launch game once first'
                                    : zh ? '状态检查中' : 'Checking'}
                      </span>
                    </div>
                    <p>
                      {disk?.state === 'updateAvailable'
                        ? zh
                          ? `当前游戏目录仍安装着旧版星枢插件（${disk.version?.replace(/^1\.0\.0-game-ui-/, '') || '旧版'}），尚未还原为官方原版。可点击右侧「更新插件至新版」升级修复，或点击「卸载并还原原版」恢复纯净客户端。`
                          : `An older XingShu plugin (${disk.version || 'older'}) is still installed in this game folder. Update to the latest version or uninstall & restore to vanilla.`
                        : zh
                          ? `星枢默认纯净启动官方游戏。仅当你需要启用下方 ${officialCount} 项局内功能或使用游戏内开房时，才需要在此安装此核心插件；随时可一键卸载还原回官方原版。`
                          : 'Hub launches the vanilla game cleanly by default. Install this optional core plugin to enable in-game modules and live room control, or restore to vanilla anytime.'}
                    </p>
                  </div>
                </div>

                <div className="pcl-core-plugin-actions">
                  {(disk?.state === 'installable' || disk?.state === 'updateAvailable') && (
                    <button
                      type="button"
                      className="btn btn-primary btn-sm"
                      disabled={!localReady || Boolean(pendingKey)}
                      onClick={() => void handleInstallCorePlugin(false)}
                    >
                      <Download size={14} />
                      <span>
                        {disk.state === 'updateAvailable'
                          ? zh ? '更新插件至新版' : 'Update Plugin'
                          : zh ? '安装官方插件 Mod' : 'Install Plugin Mod'}
                      </span>
                    </button>
                  )}
                  {localReady && disk?.installerAvailable && (
                    <button
                      type="button"
                      className="btn btn-secondary btn-sm"
                      disabled={Boolean(pendingKey) || checkingConflict}
                      onClick={() => void handleCheckCoreConflict()}
                    >
                      <ScanSearch size={14} />
                      <span>{checkingConflict ? (zh ? '扫描中…' : 'Scanning…') : (zh ? '检查冲突与状态' : 'Inspect Conflicts')}</span>
                    </button>
                  )}
                  {(disk?.state === 'installed' || disk?.state === 'updateAvailable' || disk?.state === 'incompatible') && (
                    <button
                      type="button"
                      className="btn btn-secondary btn-sm"
                      disabled={!localReady || Boolean(pendingKey)}
                      onClick={() => void handleUninstallCorePlugin()}
                    >
                      <RotateCcw size={14} />
                      <span>{zh ? '卸载并还原原版' : 'Uninstall & Restore'}</span>
                    </button>
                  )}
                </div>
              </div>

              {conflictReport && (
                <div className={`pcl-core-conflict-panel ${conflictReport.hasConflicts ? 'has-conflicts' : ''}`}>
                  <div className="pcl-core-conflict-head">
                    <div>
                      <strong>{conflictReport.summary}</strong>
                      <div className="pcl-core-conflict-meta">
                        <span>
                          {zh ? '目录状态：' : 'Target state: '}
                          {conflictReport.targetState === 'installed'
                            ? zh ? '已安装最新版' : 'Latest installed'
                            : conflictReport.targetState === 'vanilla'
                              ? zh ? '官方原版（纯净）' : 'Official vanilla'
                              : conflictReport.targetState === 'updateAvailable'
                                ? zh ? '存在旧版星枢残留（可更新或卸载还原）' : 'Older XingShu runtime installed'
                                : conflictReport.targetState === 'conflict'
                                  ? zh ? '检测到同位置第三方冲突插件' : 'Third-party conflict detected'
                                  : zh ? '资源指纹不匹配' : 'Hash mismatch'}
                        </span>
                        <span>
                          {conflictReport.hasBackup
                            ? conflictReport.backupIsVanilla
                              ? zh ? ' · 已找到官方原版备份（支持一键还原）' : ' · Vanilla backup ready'
                              : zh ? ' · 已找到历史安装前备份' : ' · Prior backup available'
                            : zh ? ' · 当前尚无安装前备份（安装新版时将自动备份）' : ' · No prior backup yet'}
                        </span>
                      </div>
                    </div>
                    <button
                      type="button"
                      className="pcl-btn-mini"
                      onClick={() => setConflictReport(null)}
                      aria-label={zh ? '收起检查报告' : 'Close inspection report'}
                    >
                      <X size={13} />
                    </button>
                  </div>

                  {conflictReport.items.length > 0 && (
                    <ul className="pcl-core-conflict-list">
                      {conflictReport.items.map((item, idx) => (
                        <li key={`${item.category}-${item.relativePath}-${idx}`}>
                          <div className="pcl-core-conflict-row">
                            <span className="pcl-core-conflict-plugin">{item.pluginName}</span>
                            <code title={item.fullPath || item.relativePath}>{item.relativePath}</code>
                            <button
                              type="button"
                              className="pcl-btn-mini pcl-core-conflict-open-btn"
                              title={item.fullPath || item.relativePath}
                              onClick={() => {
                                void invoke('launcher_reveal_conflict_item', {
                                  installationId,
                                  relativePath: item.relativePath,
                                }).catch((issue) => setNotice({ kind: 'error', text: errorMessage(issue) }));
                              }}
                            >
                              <FolderOpen size={12} />
                              <span>{zh ? '打开位置' : 'Open location'}</span>
                            </button>
                          </div>
                          {item.fullPath && (
                            <div className="pcl-core-conflict-path">{item.fullPath}</div>
                          )}
                          {item.reason && (
                            <div className="pcl-core-conflict-reason">{item.reason}</div>
                          )}
                        </li>
                      ))}
                    </ul>
                  )}

                  {conflictReport.hasConflicts && (
                    <div className="pcl-core-conflict-actions">
                      <button
                        type="button"
                        className="btn btn-primary btn-sm"
                        disabled={!localReady || Boolean(pendingKey)}
                        onClick={() => void handleInstallCorePlugin(true)}
                      >
                        <ShieldCheck size={14} />
                        <span>
                          {zh
                            ? '确认备份以上冲突文件并安装星枢官方插件 Mod'
                            : 'Confirm Backup & Install XingShu Plugin Mod'}
                        </span>
                      </button>
                    </div>
                  )}
                </div>
              )}

              {pendingKey === 'xingshu.core.plugin' && componentProgress && (
                <div className="pcl-mod-inline-progress" style={{ marginTop: 10 }}>
                  <div className="pcl-mod-inline-progress-head pcl-tabular">
                    <span>{componentProgress.detail}</span>
                    <span>
                      {componentProgress.totalBytes > 0
                        ? `${formatModBytes(componentProgress.downloadedBytes)} / ${formatModBytes(componentProgress.totalBytes)} · `
                        : ''}
                      {componentProgress.percent}%
                    </span>
                  </div>
                  <div
                    className="pcl-progress-track"
                    role="progressbar"
                    aria-valuemin={0}
                    aria-valuemax={100}
                    aria-valuenow={componentProgress.percent}
                  >
                    <div className="pcl-progress-fill" style={{ width: `${componentProgress.percent}%` }} />
                  </div>
                </div>
              )}
            </section>

            <section className="pcl-card pcl-official-batch-bar">
              <div className="pcl-official-batch-info">
                <div className="pcl-official-batch-title">
                  <Blocks size={16} />
                  <strong>{zh ? `星枢官方功能模组（${officialCount} 项独立模块）` : `XingShu Official Feature Modules (${officialCount})`}</strong>
                  <span className="pcl-count-chip pcl-tabular">
                    {zh
                      ? `已开启 ${enabledOfficialCount} / ${officialCount} 项`
                      : `${enabledOfficialCount} / ${officialCount} active`}
                  </span>
                </div>
                <p>
                  {zh
                    ? '支持「一键全部安装并启用」（自动补全核心插件 Mod），也可以不安装或在下方逐项自由开关。'
                    : `Install and enable all ${officialCount} modules at once (includes core plugin), or toggle them individually below.`}
                </p>
              </div>
              <div className="pcl-official-batch-actions">
                <button
                  type="button"
                  className="btn btn-primary btn-sm pcl-tabular"
                  disabled={!localReady || Boolean(pendingKey)}
                  onClick={() => void handleInstallAllOfficialMods()}
                >
                  <Download size={14} />
                  <span>{zh ? `一键安装全部官方模组 (${officialCount} 项)` : `Install All (${officialCount})`}</span>
                </button>
                <button
                  type="button"
                  className="btn btn-secondary btn-sm"
                  disabled={!localReady || Boolean(pendingKey) || installedOfficialCount === 0}
                  onClick={() => void handleUninstallAllOfficialMods()}
                >
                  <RotateCcw size={14} />
                  <span>{zh ? '一键全部卸载' : 'Uninstall All'}</span>
                </button>
              </div>
              {pendingKey === 'xingshu.official.batch' && installProgress && (
                <div className="pcl-mod-inline-progress" style={{ marginTop: 10 }}>
                  <div className="pcl-mod-inline-progress-head pcl-tabular">
                    <span>{installProgress.detail}</span>
                    <span>{installProgress.percent}%</span>
                  </div>
                  <div
                    className="pcl-progress-track"
                    role="progressbar"
                    aria-valuemin={0}
                    aria-valuemax={100}
                    aria-valuenow={installProgress.percent}
                  >
                    <div className="pcl-progress-fill" style={{ width: `${installProgress.percent}%` }} />
                  </div>
                </div>
              )}
            </section>
          </div>
        )}

        {railSection === 'installed' && (
          <div className="pcl-mods-stack">
            <section className="pcl-card pcl-mod-toolbar-card">
              <label className="pcl-mod-search-input">
                <Search size={16} />
                <input
                  type="search"
                  value={installedQuery}
                  onChange={(e) => setInstalledQuery(e.target.value)}
                  placeholder={zh ? '搜索已安装 Mod 名称、描述或标识…' : 'Search installed mods by name, description, or ID…'}
                />
              </label>
              <div className="pcl-mod-toolbar-actions">
                <button
                  type="button"
                  className="btn btn-secondary btn-sm"
                  disabled={!installationId}
                  onClick={() => void handleOpenFolder()}
                >
                  <FolderOpen size={14} />
                  <span>{zh ? '打开文件夹' : 'Open Folder'}</span>
                </button>
                <button
                  type="button"
                  className="btn btn-secondary btn-sm"
                  onClick={() => setRailSection('inspect')}
                >
                  <Upload size={14} />
                  <span>{zh ? '从文件安装' : 'Install File'}</span>
                </button>
                <button
                  type="button"
                  className="btn btn-primary btn-sm"
                  onClick={() => setRailSection('discover')}
                >
                  <Download size={14} />
                  <span>{zh ? '下载新 Mod' : 'Get More Mods'}</span>
                </button>
                <button
                  type="button"
                  className="btn btn-secondary btn-sm"
                  onClick={() => {
                    forceCoreRefreshRef.current = true;
                    setRevision((v) => v + 1);
                  }}
                >
                  <RefreshCw size={14} />
                  <span>{zh ? '刷新' : 'Refresh'}</span>
                </button>
              </div>
            </section>

            <section className="pcl-card pcl-mod-list-card">
              {!peAndroidMode && (
                <ModPresetBar
                  zh={zh}
                  installationId={installationId}
                  items={presetItems}
                  busy={!localReady || Boolean(pendingKey)}
                  onApply={handleApplyPreset}
                />
              )}
              <header className="pcl-card-head pcl-mod-list-head">
                <div className="pcl-mod-filter-pills">
                  <button
                    type="button"
                    className={`pcl-mod-pill ${installedFilter === 'all' ? 'is-selected' : ''}`}
                    onClick={() => setInstalledFilter('all')}
                  >
                    {zh ? `全部 (${allInstalledCount})` : `All (${allInstalledCount})`}
                  </button>
                  {updatableCount > 0 && (
                    <button
                      type="button"
                      className={`pcl-mod-pill is-update ${installedFilter === 'updatable' ? 'is-selected' : ''}`}
                      onClick={() => setInstalledFilter('updatable')}
                    >
                      {zh ? `可更新 (${updatableCount})` : `Updates (${updatableCount})`}
                    </button>
                  )}
                  <button
                    type="button"
                    className={`pcl-mod-pill ${installedFilter === 'enabled' ? 'is-selected' : ''}`}
                    onClick={() => setInstalledFilter('enabled')}
                  >
                    {zh ? `已开启 (${enabledInstalledCount})` : `Enabled (${enabledInstalledCount})`}
                  </button>
                  <button
                    type="button"
                    className={`pcl-mod-pill ${installedFilter === 'disabled' ? 'is-selected' : ''}`}
                    onClick={() => setInstalledFilter('disabled')}
                  >
                    {zh ? `已关闭 / 已下载 (${disabledInstalledCount})` : `Off / Downloaded (${disabledInstalledCount})`}
                  </button>
                  <button
                    type="button"
                    className={`pcl-mod-pill ${installedFilter === 'official' ? 'is-selected' : ''}`}
                    onClick={() => setInstalledFilter('official')}
                  >
                    {zh ? `官方模块 (${installedOfficialCount})` : `Official (${installedOfficialCount})`}
                  </button>
                  <button
                    type="button"
                    className={`pcl-mod-pill ${installedFilter === 'community' ? 'is-selected' : ''}`}
                    onClick={() => setInstalledFilter('community')}
                  >
                    {zh ? `工坊与本地 (${installedCommunityCount})` : `Workshop & Local (${installedCommunityCount})`}
                  </button>
                </div>
                <span className="pcl-count-chip pcl-mod-path-chip" title={target.selected?.install_path || ''}>
                  {target.selected?.install_path || (zh ? '未选择目录' : 'No folder')}
                </span>
              </header>

              {installedItems.length === 0 ? (
                <div className="pcl-mods-empty">
                  <Puzzle size={28} />
                  <strong>{zh ? '当前筛选下暂无已安装 Mod' : 'No installed mods match'}</strong>
                  <p>
                    {zh
                      ? `可点击上方「下载新 Mod」启用 ${officialCount} 项官方功能模块，或从社区工坊一键安装皮肤与卡图包。`
                      : 'Explore official feature modules and community workshop packs to install your first mod.'}
                  </p>
                  <button
                    type="button"
                    className="btn btn-primary btn-sm"
                    onClick={() => setRailSection('discover')}
                  >
                    {zh ? '前往探索与下载 Mod' : 'Browse Mods'}
                  </button>
                </div>
              ) : (
                <div className="pcl-mod-rows">
                  {installedItems.map((item, idx) => (
                    <article
                      key={item.key}
                      className={`pcl-mod-row is-installed ${item.disabled || (!item.enabled && item.downloaded) ? 'is-disabled' : ''}`}
                      style={{ '--stagger-index': Math.min(idx, 12) } as React.CSSProperties}
                    >
                      {renderModBadge(item, 'sm')}
                      <div className="pcl-mod-row-body">
                        <div className="pcl-mod-row-title">
                          <strong>{item.name}</strong>
                          <code className="pcl-mod-id">{item.slug}</code>
                          {item.containsCode && (
                            <span
                              className="pcl-mod-code-pill"
                              title={zh ? '含托管 C# 游戏内代码插件 (.dll)' : 'Contains managed C# code plugin (.dll)'}
                            >
                              <Code2 size={11} />
                              <span>{zh ? '含 C# 代码' : 'C# Code'}</span>
                            </span>
                          )}
                          {item.hasUpdate && (
                            <span className="pcl-mod-chip is-update pcl-tabular">
                              {zh
                                ? item.version ? `可更新 v${item.version}` : '可更新'
                                : item.version ? `Update v${item.version}` : 'Update'}
                            </span>
                          )}
                          {item.needsAdaptation && (
                            <span
                              className="pcl-mod-chip is-update"
                              title={item.adaptationReason || (zh ? '当前游戏清单已变化，需要重新适配' : 'Active game catalog changed; re-adaptation required')}
                            >
                              {zh ? '需重新适配' : 'Needs adaptation'}
                            </span>
                          )}
                          {item.enabled ? (
                            <span className="pcl-mod-chip is-on">{zh ? '已开启' : 'Enabled'}</span>
                          ) : item.installed ? (
                            <span className="pcl-mod-chip is-off">{item.disabled ? (zh ? '已关闭' : 'Disabled') : (zh ? '操作未完成' : 'Needs recovery')}</span>
                          ) : (
                            <span className="pcl-mod-chip">{zh ? '已下载' : 'Downloaded'}</span>
                          )}
                        </div>
                        <p className="pcl-mod-row-desc">
                          {item.needsAdaptation && item.adaptationReason ? item.adaptationReason : item.description}
                        </p>
                      </div>
                      <div className="pcl-mod-row-actions">
                        <button
                          type="button"
                          className="btn btn-secondary btn-sm"
                          onClick={() => setDetailKey(item.key)}
                        >
                          {zh ? '详情' : 'Info'}
                        </button>
                        {renderActionButton(item, true)}
                      </div>
                    </article>
                  ))}
                </div>
              )}
            </section>
          </div>
        )}

        {railSection === 'discover' && (
          <div className="pcl-mods-stack">
            <section className="pcl-card pcl-atelier-banner">
              <div className="pcl-atelier-banner-main">
                <div className="pcl-atelier-baseline-pill">
                  <span className="pcl-atelier-dot" />
                  <span>
                    {zh
                      ? `吉星派对 v3.3.0 · 资源 160 · ${officialCount} 项官方模块`
                      : `Astral Party v3.3.0 · Res 160 · ${officialCount} Official Modules`}
                  </span>
                </div>
                <h2 className="pcl-atelier-title">
                  {zh ? '星枢模组工坊' : 'XingShu Mod Workshop'}
                  <span className="pcl-atelier-title-accent">
                    {zh ? ' · 桌面直装馆' : ' · Desktop Gallery'}
                  </span>
                </h2>
                <p className="pcl-atelier-subtitle">
                  {zh
                    ? '对齐最新星枢网页工坊目录与角色表情表态，无需切换浏览器即可点选表情回应并一键无损装卸。'
                    : 'Synced with the latest XingShu Web Workshop catalog and character sticker reactions, with one-click verified installs.'}
                </p>
              </div>
              <div className="pcl-atelier-banner-side">
                <div className="pcl-atelier-kpis pcl-tabular">
                  <div>
                    <strong>{unifiedItems.length}</strong>
                    <span>{zh ? '可用模组' : 'Mods'}</span>
                  </div>
                  <div>
                    <strong>{officialCount}</strong>
                    <span>{zh ? '官方模块' : 'Official'}</span>
                  </div>
                  <div>
                    <strong>{allInstalledCount}</strong>
                    <span>{zh ? '已安装' : 'Installed'}</span>
                  </div>
                </div>
                <div className="pcl-layout-toggle" role="group" aria-label={zh ? '切换卡片视图' : 'Switch layout'}>
                  <button
                    type="button"
                    className={discoverLayout === 'grid' ? 'is-active' : ''}
                    onClick={() => handleSetDiscoverLayout('grid')}
                    title={zh ? '双列卡片视图（对齐网页工坊）' : 'Card Grid View'}
                  >
                    <LayoutGrid size={13} />
                    <span>{zh ? '卡片' : 'Grid'}</span>
                  </button>
                  <button
                    type="button"
                    className={discoverLayout === 'list' ? 'is-active' : ''}
                    onClick={() => handleSetDiscoverLayout('list')}
                    title={zh ? '紧凑列表视图' : 'Compact List View'}
                  >
                    <List size={13} />
                    <span>{zh ? '列表' : 'List'}</span>
                  </button>
                </div>
              </div>
            </section>

            <section className="pcl-card pcl-mod-filter-card">
              <div className="pcl-mod-filter-head">
                <h2>{zh ? '筛选与搜索 Mod' : 'Search & Filter Mods'}</h2>
                <span>
                  {zh
                    ? `当前显示 ${filteredDiscoverItems.length} / ${unifiedItems.length} 项`
                    : `Showing ${filteredDiscoverItems.length} / ${unifiedItems.length} mods`}
                </span>
              </div>

              <div className="pcl-mod-filter-grid">
                <label className="pcl-filter-field is-wide">
                  <span>{zh ? '名称' : 'Name'}</span>
                  <div className="pcl-filter-input-wrap">
                    <Search size={14} />
                    <input
                      type="search"
                      value={searchInput}
                      onChange={(e) => setSearchInput(e.target.value)}
                      placeholder={zh ? '输入 Mod 名称、作者、标签或 Bundle 名…' : 'Search name, author, tag, or bundle…'}
                    />
                  </div>
                </label>

                <label className="pcl-filter-field">
                  <span>{zh ? '来源' : 'Source'}</span>
                  <select value={sourceFilter} onChange={(e) => setSourceFilter(e.target.value as SourceFilter)}>
                    <option value="all">{zh ? '全部来源' : 'All Sources'}</option>
                    <option value="official">{zh ? '星枢官方 (.xspkg)' : 'XingShu Official (.xspkg)'}</option>
                    <option value="workshop">{zh ? '社区工坊' : 'Community Workshop'}</option>
                  </select>
                </label>

                <label className="pcl-filter-field">
                  <span>{zh ? '类型' : 'Category'}</span>
                  <select value={categoryFilter} onChange={(e) => setCategoryFilter(e.target.value as WorkshopCategory)}>
                    {WORKSHOP_CATEGORIES.map((c) => (
                      <option key={c.id} value={c.id}>
                        {zh ? c.labelZh : c.labelEn}
                      </option>
                    ))}
                  </select>
                </label>

                <label className="pcl-filter-field">
                  <span>{zh ? '状态' : 'Status'}</span>
                  <select value={statusFilter} onChange={(e) => setStatusFilter(e.target.value as StatusFilter)}>
                    <option value="all">{zh ? '全部状态' : 'All Status'}</option>
                    {updatableCount > 0 && (
                      <option value="updatable">{zh ? `可更新 (${updatableCount})` : `Updates (${updatableCount})`}</option>
                    )}
                    <option value="available">{zh ? '未安装' : 'Not Installed'}</option>
                    <option value="installed">{zh ? '已安装' : 'Installed'}</option>
                  </select>
                </label>

                <label className="pcl-filter-field">
                  <span>{zh ? '排序' : 'Sort'}</span>
                  <select value={sortMode} onChange={(e) => setSortMode(e.target.value as SortMode)}>
                    <option value="recommended">{zh ? '默认推荐' : 'Recommended'}</option>
                    <option value="downloads">{zh ? '最多下载' : 'Most Downloaded'}</option>
                    <option value="reactions">{zh ? '最多表态' : 'Most Reacted'}</option>
                    <option value="name">{zh ? '名称 A–Z' : 'Name A–Z'}</option>
                    <option value="size_asc">{zh ? '体积由小到大' : 'Smallest First'}</option>
                    <option value="size_desc">{zh ? '体积由大到小' : 'Largest First'}</option>
                  </select>
                </label>
              </div>

              <div className="pcl-mod-filter-foot">
                <div className="pcl-mod-quick-tags">
                  <button
                    type="button"
                    className={`pcl-tag-chip ${tagFilter === '' ? 'is-selected' : ''}`}
                    onClick={() => setTagFilter('')}
                  >
                    {zh ? '全部标签' : 'All Tags'}
                  </button>
                  {OFFICIAL_SUB_GROUPS.map((g) => (
                    <button
                      key={g.id}
                      type="button"
                      className={`pcl-tag-chip ${tagFilter === g.labelZh ? 'is-selected' : ''}`}
                      onClick={() => setTagFilter((prev) => (prev === g.labelZh ? '' : g.labelZh))}
                    >
                      {zh ? g.labelZh : g.labelEn}
                    </button>
                  ))}
                </div>
                <div className="pcl-mod-filter-btns">
                  <button
                    type="button"
                    className="btn btn-secondary btn-sm"
                    onClick={resetDiscoverFilters}
                  >
                    {zh ? '重置条件' : 'Reset'}
                  </button>
                  <button
                    type="button"
                    className="btn btn-secondary btn-sm"
                    disabled={workshopLoading}
                    onClick={() => {
                      forceCoreRefreshRef.current = true;
                      setRevision((v) => v + 1);
                    }}
                  >
                    <RefreshCw size={13} className={workshopLoading ? 'pcl-spin' : ''} />
                    <span>{zh ? '刷新目录' : 'Refresh'}</span>
                  </button>
                </div>
              </div>
            </section>

            {workshopError && (
              <div className="pcl-guidance-banner is-warning">
                <Info size={16} />
                <span>{zh ? `服务器暂未连接（仍可管理已安装模组）：${workshopError}` : `Workshop offline (installed mods are still available): ${workshopError}`}</span>
              </div>
            )}

            <section className="pcl-card">
              {filteredDiscoverItems.length === 0 ? (
                <div className="pcl-mods-empty">
                  <Search size={26} />
                  <strong>{zh ? '没有符合筛选条件的模组' : 'No matching mods found'}</strong>
                  <p>{zh ? '尝试清空搜索关键词或点击重置条件。' : 'Try clearing your search or resetting filters.'}</p>
                  <button type="button" className="btn btn-secondary btn-sm" onClick={resetDiscoverFilters}>
                    {zh ? '重置筛选条件' : 'Reset Filters'}
                  </button>
                </div>
              ) : (
                <div className={`pcl-mod-rows ${discoverLayout === 'grid' ? 'is-grid' : 'is-list'}`}>
                  {filteredDiscoverItems.map((item, idx) => {
                    const ws = item.workshopItem;
                    const inspiration = resolveInspirationCredit(item);
                    const reactionTotal = ws?.reactionTotal
                      ?? ws?.reactions?.reduce((sum, entry) => sum + entry.count, 0)
                      ?? 0;
                    const authorColor = ws?.authorAvatarColor
                      || (ws?.authorIsOfficial || item.sourceKind === 'official' ? '#2f7cf6' : '#f02878');
                    const onCardClick = (e: React.MouseEvent<HTMLElement>) => {
                      const target = e.target as HTMLElement | null;
                      if (target?.closest('a, button, input, select, textarea, [role="dialog"], .mr-emote-bar')) {
                        return;
                      }
                      setDetailKey(item.key);
                    };
                    const onCardKeyDown = (e: React.KeyboardEvent<HTMLElement>) => {
                      const target = e.target as HTMLElement | null;
                      if (target?.closest('a, button, input, select, textarea, [role="dialog"], .mr-emote-bar')) {
                        return;
                      }
                      if (e.key === 'Enter' || e.key === ' ') {
                        e.preventDefault();
                        setDetailKey(item.key);
                      }
                    };

                    return (
                      <article
                        key={item.key}
                        role="button"
                        tabIndex={0}
                        aria-label={`${item.name} — ${zh ? '点击进入详情与下载' : 'Open mod details'}`}
                        className={`pcl-mod-row is-discover ${item.installed ? 'is-installed' : ''}`}
                        style={{ '--stagger-index': Math.min(idx, 12) } as React.CSSProperties}
                        onClick={onCardClick}
                        onKeyDown={onCardKeyDown}
                      >
                        {renderModBadge(item, 'md')}
                        <div className="pcl-mod-row-body">
                          <div className="pcl-mod-row-title">
                            <strong>{item.name}</strong>
                            <span className="pcl-mod-author-chip">
                              <PlatformUserAvatar
                                name={item.author}
                                avatarUrl={ws?.authorAvatarUrl}
                                avatarColor={authorColor}
                                size={16}
                                fontSize={9}
                              />
                              <span>by {item.author}</span>
                            </span>
                            <span className={`pcl-mod-kind-pill ${item.installKind === 'xspkg' || item.installKind === 'native_config' ? 'is-xspkg' : ''}`}>
                              {installKindLabel(item.installKind)}
                            </span>
                            {item.containsCode && (
                              <span
                                className="pcl-mod-code-pill"
                                title={
                                  item.dllFiles && item.dllFiles.length > 0
                                    ? item.dllFiles
                                        .map((d) => `${d.name}${d.assemblyName ? ` [${d.assemblyName}]` : ''}`)
                                        .join('\n')
                                    : zh
                                      ? '含托管 C# 游戏内代码插件 (.dll)，首次安装将提示确认'
                                      : 'Contains managed C# code plugin (.dll)'
                                }
                              >
                                <Code2 size={11} />
                                <span>{zh ? '含 C# 代码' : 'C# Code'}</span>
                              </span>
                            )}
                          </div>
                          <p className="pcl-mod-row-desc">
                          {item.needsAdaptation && item.adaptationReason ? item.adaptationReason : item.description}
                        </p>
                          <div className="pcl-mod-row-tags">
                            <span className="pcl-mod-tag-pill pcl-mod-cat-pill">{item.categoryLabel}</span>
                            {modPlatformSummaryBadge(item, zh) && (
                              <span className="pcl-mod-chip is-multi pcl-tabular">
                                {modPlatformSummaryBadge(item, zh)}
                              </span>
                            )}
                            {item.tags.slice(0, 3).map((tag) => (
                              <span key={tag} className="pcl-mod-tag-pill">
                                {tag}
                              </span>
                            ))}
                            {item.version && <span className="pcl-mod-tag-pill pcl-tabular">v{item.version}</span>}
                            {inspiration && (
                              <button
                                type="button"
                                className="pcl-inspiration-chip"
                                title={`${zh ? '点击打开灵感来源仓库' : 'Open inspiration repo'}: ${inspiration.url}`}
                                onClick={(e) => {
                                  e.stopPropagation();
                                  void openExternalUrl(inspiration.url);
                                }}
                              >
                                <span>{zh ? `灵感致谢 · ${inspiration.author}` : `Inspired by ${inspiration.author}`}</span>
                                <ExternalLink size={11} />
                              </button>
                            )}
                          </div>
                          {activeProgressFor(item) && (
                            <div className="pcl-mod-inline-progress">
                              <div className="pcl-mod-inline-progress-head pcl-tabular">
                                <span>{activeProgressFor(item)!.detail}</span>
                                <span>
                                  {activeProgressFor(item)!.totalBytes > 0
                                    ? `${formatModBytes(activeProgressFor(item)!.downloadedBytes)} / ${formatModBytes(activeProgressFor(item)!.totalBytes)} · `
                                    : ''}
                                  {activeProgressFor(item)!.percent}%
                                </span>
                              </div>
                              <div
                                className="pcl-progress-track"
                                role="progressbar"
                                aria-valuemin={0}
                                aria-valuemax={100}
                                aria-valuenow={activeProgressFor(item)!.percent}
                              >
                                <div className="pcl-progress-fill" style={{ width: `${activeProgressFor(item)!.percent}%` }} />
                              </div>
                            </div>
                          )}
                          {ws && (
                            <div className="pcl-mod-row-reactions" onClick={(e) => e.stopPropagation()}>
                              <EmoteReactionBar
                                modId={ws.id}
                                reactions={ws.reactions}
                                reactionTotal={ws.reactionTotal}
                                viewerEmoteId={ws.viewerState?.viewerEmoteId}
                                viewerEmoteIds={ws.viewerState?.viewerEmoteIds}
                                mode="card"
                                onUpdated={(next) => handleReactionUpdated(ws.id, next)}
                              />
                            </div>
                          )}
                        </div>
                        <div className="pcl-mod-row-aside">
                          {item.isFrameworkFreeNative ? (
                            <div onClick={(e) => e.stopPropagation()}>
                              {renderToggleSwitch(item)}
                            </div>
                          ) : item.hasUpdate && item.canDirectWorkshopInstall ? (
                            <button
                              type="button"
                              className="btn btn-primary btn-sm pcl-tabular pcl-mod-update-cta"
                              disabled={Boolean(pendingKey) || !installationId}
                              onClick={(e) => {
                                e.stopPropagation();
                                void handleInstall(item, false, true);
                              }}
                              title={
                                item.installedVersion && item.version
                                  ? zh
                                    ? `已安装 v${item.installedVersion}，点击更新至 v${item.version}`
                                    : `Installed v${item.installedVersion}, click to update to v${item.version}`
                                  : zh
                                    ? '点击更新至最新版本'
                                    : 'Click to update to latest'
                              }
                            >
                              <RefreshCw size={12} />
                              <span>
                                {pendingKey === item.key || pendingKey === item.id
                                  ? activeProgressFor(item)
                                    ? `${activeProgressFor(item)!.percent}%`
                                    : zh ? '更新中…' : 'Updating…'
                                  : zh ? '更新' : 'Update'}
                              </span>
                            </button>
                          ) : item.installed ? (
                            <span className={`pcl-mod-installed-pill ${item.enabled ? 'is-on' : 'is-off'}`}>
                              <CheckCircle2 size={13} />
                              <span>
                                {item.enabled
                                  ? zh
                                    ? '已安装'
                                    : 'Installed'
                                  : item.disabled
                                    ? zh
                                      ? '已安装 · 已关闭'
                                      : 'Installed · Off'
                                    : zh
                                      ? '已安装'
                                      : 'Installed'}
                              </span>
                            </span>
                          ) : item.downloaded ? (
                            <span className="pcl-mod-installed-pill is-dl">
                              <CheckCircle2 size={13} />
                              <span>{zh ? '已下载' : 'Downloaded'}</span>
                            </span>
                          ) : null}
                          {ws && (
                            <div className="pcl-mod-row-metrics pcl-tabular">
                              <span title={zh ? '下载次数' : 'Downloads'}>
                                <Download size={13} />
                                {ws.downloads ?? 0}
                              </span>
                              <span title={zh ? '表情回应数' : 'Sticker reactions'}>
                                <SmilePlus size={13} />
                                {reactionTotal}
                              </span>
                              {(ws.galleryCount ?? 0) > 0 && (
                                <span title={zh ? '展示图数量' : 'Gallery images'}>
                                  <Images size={13} />
                                  {ws.galleryCount}
                                </span>
                              )}
                            </div>
                          )}
                          <div className="pcl-mod-row-submetrics pcl-tabular">
                            {item.sizeBytes > 0 && <span>{formatModBytes(item.sizeBytes)}</span>}
                            {item.sha256 && (
                              <span title={`SHA-256: ${item.sha256}`}>
                                <ShieldCheck size={12} color="var(--accent-text)" />
                              </span>
                            )}
                            {item.version && <span>v{item.version}</span>}
                          </div>
                        </div>
                      </article>
                    );
                  })}
                </div>
              )}
            </section>
          </div>
        )}

        {railSection === 'inspect' && (
          <div className="pcl-mods-stack">
            <ModDropInspector
              installationId={installationId || null}
              onBusy={(busy) => setPendingKey(busy ? 'drop' : '')}
              disabled={Boolean(pendingKey)}
              onInstalled={() => setRevision((v) => v + 1)}
              showInstalled={false}
              onOpenInstalled={() => setRailSection('installed')}
            />
          </div>
        )}

        {railSection === 'local' && (
          <div className="pcl-mods-stack">
            <section className="pcl-card pcl-mod-toolbar-card">
              <div className="pcl-mod-row-body">
                <strong>{zh ? '导入本地 Mod' : 'Import a local mod'}</strong>
                <p className="pcl-mod-row-desc">{zh ? '选择或拖入模组包，核对适配和替换文件后安装。' : 'Choose or drop a mod package to check its compatibility before installing.'}</p>
              </div>
              <button type="button" className="btn btn-primary btn-sm" onClick={() => setRailSection('inspect')}>
                <ScanSearch size={14} />
                {zh ? '检测本地包' : 'Inspect Local Package'}
              </button>
            </section>
            {target.selected ? (
              <ExternalModsPanel
                key={`ext-${target.selected.id}`}
                installationId={target.selected.id}
                onBusy={(busy) => setPendingKey(busy ? 'ext' : '')}
                disabled={Boolean(pendingKey)}
                showInstalled={false}
                onChanged={() => setRevision((v) => v + 1)}
              />
            ) : (
              <section className="pcl-card">
                <div className="pcl-mods-empty">
                  <FolderOpen size={26} />
                  <strong>{zh ? '请先在左侧选择游戏安装目录' : 'Select a game folder on the left first'}</strong>
                  <p>{zh ? '选择安装目录后即可验证并导入本地 .xspkg / .zip 或排查外部模组。' : 'Choose an installation directory to import local archives or inspect external mods.'}</p>
                </div>
              </section>
            )}
          </div>
        )}
          </>
        )}
      </div>

      {detailItem && (() => {
        const detailWs = detailFull?.id === detailItem.workshopItem?.id
          ? detailFull
          : detailItem.workshopItem || null;
        const detailVersions: WorkshopVersionEntry[] = detailWs?.versions || [];
        const hasMultipleVersions = detailVersions.length > 1 || (detailWs?.versionCount ?? 0) > 1;
        const activeReactions = detailWs?.reactions || [];
        const activeReactionTotal = detailWs?.reactionTotal
          ?? activeReactions.reduce((sum, entry) => sum + entry.count, 0);
        const detailGallery = detailWs?.gallery || [];
        const webModUrl = detailItem.externalUrl
          || (detailWs
            ? `https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/mod/${encodeURIComponent(detailWs.slug || detailWs.id)}`
            : null);
        const modalRoot = typeof document !== 'undefined'
          ? (document.querySelector('.launcher-frame') as HTMLElement | null) ?? document.body
          : null;

        if (!modalRoot) return null;

        return createPortal(
          <div
            className="pcl-mod-modal-backdrop"
            data-pcl-theme={theme}
            onClick={() => setDetailKey(null)}
          >
            <div
              className="pcl-mod-modal"
              role="dialog"
              aria-modal="true"
              aria-label={detailItem.name}
              onClick={(e) => e.stopPropagation()}
            >
              <header className="pcl-mod-modal-head">
                {renderModBadge(detailItem, 'lg')}
                <div className="pcl-mod-modal-title">
                  <div className="pcl-mod-modal-title-row">
                    <h3>{detailItem.name}</h3>
                    {(detailItem.containsCode || detailWs?.containsCode) && (
                      <span className="pcl-mod-code-pill">
                        <Code2 size={11} />
                        <span>{zh ? '含 C# 代码插件 (.dll)' : 'C# Code Plugin (.dll)'}</span>
                      </span>
                    )}
                    <span className="pcl-mod-chip pcl-tabular">v{detailItem.version}</span>
                    {detailItem.hasUpdate && (
                      <span className="pcl-mod-chip is-update pcl-tabular">
                        {detailItem.installedVersion
                          ? zh ? `有更新 (当前 v${detailItem.installedVersion})` : `Update (v${detailItem.installedVersion})`
                          : zh ? '有更新' : 'Update'}
                      </span>
                    )}
                    {detailItem.installed ? (
                      <span className={`pcl-mod-chip ${detailItem.enabled ? 'is-on' : 'is-off'}`}>
                        {detailItem.enabled ? (zh ? '已开启' : 'Enabled') : zh ? '已关闭' : 'Disabled'}
                      </span>
                    ) : (
                      <span className="pcl-mod-chip">{zh ? '未安装' : 'Not installed'}</span>
                    )}
                  </div>
                  <p className="pcl-mod-modal-sub pcl-tabular">
                    <span>
                      {detailItem.author} · {detailItem.categoryLabel} · {installKindLabel(detailItem.installKind)}
                    </span>
                    {(detailWs?.downloads ?? 0) > 0 && (
                      <span>· {detailWs?.downloads} {zh ? '次下载' : 'downloads'}</span>
                    )}
                  </p>
                  {detailItem.tags.length > 0 && (
                    <div className="pcl-mod-modal-tags">
                      {detailItem.tags.slice(0, 5).map((tag) => (
                        <span key={tag} className="pcl-mod-tag-pill">
                          {tag}
                        </span>
                      ))}
                    </div>
                  )}
                </div>
                <button
                  type="button"
                  className="pcl-mod-modal-close"
                  onClick={() => setDetailKey(null)}
                  aria-label={zh ? '关闭详情' : 'Close'}
                >
                  <X size={16} />
                </button>
              </header>

              <div className="pcl-mod-modal-body">
                {detailWs && (
                  <section className="pcl-mod-modal-reactions" aria-label={zh ? '角色表情回应' : 'Reactions'}>
                    <div className="pcl-mod-modal-reactions-head">
                      <strong>{zh ? '角色表情回应' : 'Character Reactions'}</strong>
                      <span className="pcl-tabular">
                        {activeReactionTotal > 0
                          ? zh
                            ? `共 ${activeReactionTotal} 次回应`
                            : `${activeReactionTotal} reactions`
                          : zh
                            ? '选一个游戏角色表情回应吧'
                            : 'Pick a character sticker reaction'}
                      </span>
                    </div>
                    <EmoteReactionBar
                      modId={detailWs.id}
                      reactions={activeReactions}
                      reactionTotal={activeReactionTotal}
                      viewerEmoteId={detailWs.viewerState?.viewerEmoteId}
                      viewerEmoteIds={detailWs.viewerState?.viewerEmoteIds}
                      mode="detail"
                      onUpdated={(next) => handleReactionUpdated(detailWs.id, next)}
                    />
                  </section>
                )}

                {detailGallery.length > 0 && (
                  <section className="pcl-mod-modal-gallery" aria-label={zh ? '效果展示' : 'Gallery'}>
                    {detailGallery.map((img) => {
                      const imgUrl = workshopAssetUrl(img.url);
                      return (
                        <button
                          key={img.id}
                          type="button"
                          className="pcl-mod-modal-thumb"
                          onClick={() => setLightboxImage({ url: imgUrl, caption: img.caption })}
                          title={img.caption || detailItem.name}
                        >
                          <img src={imgUrl} alt={img.caption || detailItem.name} loading="lazy" />
                        </button>
                      );
                    })}
                  </section>
                )}

                {(detailItem.containsCode || detailWs?.containsCode) && (() => {
                  const dlls = detailWs?.dllFiles || detailItem.dllFiles || [];
                  return (
                    <section className="pcl-code-notice-box" aria-label={zh ? '代码插件说明' : 'Code plugin notice'}>
                      <div className="pcl-code-notice-head">
                        <AlertTriangle size={14} />
                        <span>
                          {zh
                            ? '此社区模组包含托管 C# 程序集 (.dll)，将在游戏进程内执行自定义代码'
                            : 'This community mod contains managed C# assemblies (.dll) executed in-game'}
                        </span>
                      </div>
                      {dlls.length > 0 && (
                        <div className="pcl-code-dll-list pcl-tabular">
                          {dlls.map((d) => (
                            <div key={`${d.name}:${d.sha256}`} className="pcl-code-dll-row" title={d.sha256}>
                              <code>{d.name}</code>
                              {d.assemblyName && <span>[{d.assemblyName}]</span>}
                              <span>{formatModBytes(d.sizeBytes)}</span>
                              <code>SHA-256: {d.sha256.slice(0, 14)}…</code>
                            </div>
                          ))}
                        </div>
                      )}
                    </section>
                  );
                })()}

                <div className="pcl-mod-modal-desc">
                  {detailWs?.longDescription || detailItem.description}
                </div>

                <div className="pcl-mod-modal-meta">
                  <div>
                    <small>{zh ? '标识符' : 'Identifier'}</small>
                    <code>{detailItem.id}</code>
                  </div>
                  <div>
                    <small>{zh ? '资源体积' : 'Size'}</small>
                    <strong className="pcl-tabular">
                      {detailItem.sizeBytes > 0
                        ? formatModBytes(detailItem.sizeBytes)
                        : detailItem.isFrameworkFreeNative
                          ? zh ? '原生配置（免下载）' : 'Native Config'
                          : zh ? '本地内置包' : 'Built-in'}
                    </strong>
                  </div>
                  <div>
                    <small>{zh ? '支持方案' : 'Distribution'}</small>
                    <strong>{installKindLabel(detailItem.installKind)}</strong>
                  </div>
                  <div className="is-full">
                    <small>{zh ? '适用渠道' : 'Supported Channels'}</small>
                    <div className="pcl-mod-modal-platforms">
                      {detailItem.platforms.map((plat) => (
                        <span key={plat} className="pcl-mod-chip">
                          {plat}
                        </span>
                      ))}
                    </div>
                  </div>
                  {detailItem.sha256 && (
                    <div className="is-full">
                      <small>SHA-256</small>
                      <code>{detailItem.sha256}</code>
                    </div>
                  )}
                  {detailItem.targetInfo && (
                    <div className="is-full">
                      <small>{zh ? '目标路径' : 'Target'}</small>
                      <code>{detailItem.targetInfo}</code>
                    </div>
                  )}
                  {(() => {
                    const credit = resolveInspirationCredit(detailItem);
                    if (!credit) return null;
                    return (
                      <div className="is-full">
                        <small>{zh ? '灵感来源与原作者致谢' : 'Inspiration & Original Author'}</small>
                        <button
                          type="button"
                          className="pcl-inspiration-link"
                          onClick={() => void openExternalUrl(credit.url)}
                        >
                          <span>{credit.author} · {credit.repoName}</span>
                          <ExternalLink size={12} />
                        </button>
                      </div>
                    );
                  })()}
                </div>

                {hasMultipleVersions && (
                  <div className="pcl-mod-modal-versions">
                    <div className="pcl-mod-modal-versions-head">
                      <strong>{zh ? '可选版本与平台方案' : 'Available Editions & Versions'}</strong>
                      <span className="pcl-tabular">
                        {detailLoading && detailVersions.length === 0
                          ? zh
                            ? '加载中…'
                            : 'Loading…'
                          : zh
                            ? `共 ${detailVersions.length} 个版本`
                            : `${detailVersions.length} versions`}
                      </span>
                    </div>
                    <div className="pcl-mod-ver-list">
                      {detailVersions.map((ver, idx) => {
                        const verUrl = ver.downloadUrl ? workshopAssetUrl(ver.downloadUrl) : '';
                        const platText = ver.platformLabel || ver.platforms.join(' / ');
                        return (
                          <div key={ver.id || `${ver.version}-${idx}`} className="pcl-mod-ver-row">
                            <div className="pcl-mod-ver-info">
                              <div className="pcl-mod-ver-title">
                                <strong>{ver.title || ver.fileName || `v${ver.version}`}</strong>
                                <span className="pcl-mod-chip pcl-tabular">v{ver.version}</span>
                                {platText && <span className="pcl-mod-chip is-multi">{platText}</span>}
                              </div>
                              <div className="pcl-mod-ver-sub pcl-tabular">
                                <span>{ver.fileName}</span>
                                {ver.sizeBytes > 0 && <span>· {formatModBytes(ver.sizeBytes)}</span>}
                                {ver.gameVersion && <span>· Game {ver.gameVersion}</span>}
                              </div>
                              {ver.notes && <p className="pcl-mod-ver-note">{ver.notes}</p>}
                            </div>
                            {verUrl && (
                              <button
                                type="button"
                                className="btn btn-primary btn-sm"
                                onClick={() => void openExternalUrl(verUrl)}
                              >
                                <Download size={13} />
                                <span>{zh ? '下载' : 'Download'}</span>
                              </button>
                            )}
                          </div>
                        );
                      })}
                    </div>
                  </div>
                )}
              </div>

              <footer className="pcl-mod-modal-foot">
                <div className="pcl-mod-modal-foot-links">
                  {webModUrl && (
                    <button
                      type="button"
                      className="btn btn-secondary btn-sm"
                      onClick={() => void openExternalUrl(webModUrl)}
                    >
                      <ExternalLink size={13} />
                      <span>{zh ? '网页工坊查看' : 'View on Web'}</span>
                    </button>
                  )}
                </div>
                <div className="pcl-mod-modal-foot-actions">
                  {renderActionButton(detailItem)}
                  <button type="button" className="btn btn-secondary btn-sm" onClick={() => setDetailKey(null)}>
                    {zh ? '关闭' : 'Close'}
                  </button>
                </div>
              </footer>
            </div>

            {lightboxImage && (
              <div
                className="pcl-mod-lightbox"
                role="dialog"
                aria-modal="true"
                onClick={(e) => {
                  e.stopPropagation();
                  setLightboxImage(null);
                }}
              >
                <div className="pcl-mod-lightbox-inner" onClick={(e) => e.stopPropagation()}>
                  <button
                    type="button"
                    className="pcl-mod-modal-close pcl-mod-lightbox-close"
                    onClick={() => setLightboxImage(null)}
                    aria-label={zh ? '关闭预览图' : 'Close image'}
                  >
                    <X size={16} />
                  </button>
                  <img src={lightboxImage.url} alt={lightboxImage.caption || detailItem.name} />
                  {lightboxImage.caption && <p>{lightboxImage.caption}</p>}
                </div>
              </div>
            )}
          </div>,
          modalRoot,
        );
      })()}

      {codeInstallConfirm && (() => {
        const modalRoot = typeof document !== 'undefined'
          ? (document.querySelector('.launcher-frame') as HTMLElement | null) ?? document.body
          : null;
        if (!modalRoot) return null;
        const targetItem = codeInstallConfirm.item;
        const dlls = targetItem.workshopItem?.dllFiles || targetItem.dllFiles || [];
        return createPortal(
          <div
            className="pcl-mod-modal-backdrop"
            data-pcl-theme={theme}
            style={{ zIndex: 9650 }}
            onClick={() => setCodeInstallConfirm(null)}
          >
            <div
              className="pcl-mod-modal"
              role="dialog"
              aria-modal="true"
              aria-label={zh ? '确认安装含 C# 代码的社区插件' : 'Confirm C# Code Plugin Installation'}
              style={{ width: 'min(520px, calc(100vw - 32px))' }}
              onClick={(e) => e.stopPropagation()}
            >
              <header className="pcl-mod-modal-head">
                <div className="pcl-mod-modal-title">
                  <div className="pcl-mod-modal-title-row">
                    <h3>{zh ? '确认安装社区代码插件' : 'Confirm Code Plugin Installation'}</h3>
                    <span className="pcl-mod-code-pill">
                      <Code2 size={11} />
                      <span>{zh ? '含 C# 代码 (.dll)' : 'C# Code (.dll)'}</span>
                    </span>
                  </div>
                  <p className="pcl-mod-modal-sub pcl-tabular">
                    {targetItem.name} · {targetItem.author}
                    {targetItem.version ? ` · v${targetItem.version}` : ''}
                  </p>
                </div>
                <button
                  type="button"
                  className="pcl-mod-modal-close"
                  onClick={() => setCodeInstallConfirm(null)}
                  aria-label={zh ? '取消' : 'Cancel'}
                >
                  <X size={16} />
                </button>
              </header>

              <div className="pcl-mod-modal-body">
                <div className="pcl-code-notice-box">
                  <div className="pcl-code-notice-head">
                    <AlertTriangle size={15} />
                    <span>{zh ? '与纯皮肤/资源包不同，该插件将在游戏内运行 C# 代码' : 'Runs managed C# code inside the game process'}</span>
                  </div>
                  <p style={{ margin: 0 }}>
                    {zh
                      ? '安装前启动器会自动校验 PE/.NET 托管程序集头与官方保留名黑名单，防止覆盖系统与核心组件；但托管代码本身仍具有读写本地文件或发起网络请求的能力，请仅在信任作者与功能来源后继续安装。'
                      : 'The launcher verifies PE/.NET managed headers and blocks reserved core names, but managed plugins can still run custom logic in-game. Continue only if you trust the author.'}
                  </p>
                  {dlls.length > 0 && (
                    <div className="pcl-code-dll-list pcl-tabular">
                      {dlls.map((d) => (
                        <div key={`${d.name}:${d.sha256}`} className="pcl-code-dll-row" title={d.sha256}>
                          <code>{d.name}</code>
                          {d.assemblyName && <span>[{d.assemblyName}]</span>}
                          <span>{formatModBytes(d.sizeBytes)}</span>
                          <code>{d.sha256.slice(0, 16)}…</code>
                        </div>
                      ))}
                    </div>
                  )}
                  {targetItem.sha256 && (
                    <div className="pcl-tabular" style={{ fontSize: 11.5, opacity: 0.85 }}>
                      {zh ? '压缩包 SHA-256：' : 'Archive SHA-256: '}
                      <code>{targetItem.sha256.slice(0, 24)}…</code>
                    </div>
                  )}
                </div>
              </div>

              <footer className="pcl-mod-modal-foot">
                <div className="pcl-mod-modal-foot-links" />
                <div className="pcl-mod-modal-foot-actions">
                  <button
                    type="button"
                    className="btn btn-secondary btn-sm"
                    onClick={() => setCodeInstallConfirm(null)}
                  >
                    {zh ? '取消' : 'Cancel'}
                  </button>
                  <button
                    type="button"
                    className="btn btn-primary btn-sm"
                    onClick={() => {
                      const req = codeInstallConfirm;
                      setCodeInstallConfirm(null);
                      void handleInstall(req.item, req.skipConflicts, req.replaceExisting, true);
                    }}
                  >
                    <Download size={13} />
                    <span>{zh ? '确认并安装' : 'Confirm & Install'}</span>
                  </button>
                </div>
              </footer>
            </div>
          </div>,
          modalRoot,
        );
      })()}
    </div>
  );
}
