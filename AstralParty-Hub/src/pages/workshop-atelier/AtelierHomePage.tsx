import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  ArrowRight,
  Blocks,
  Bot,
  Check,
  ChevronDown,
  ChevronLeft,
  ChevronRight,
  Compass,
  Download,
  Heart,
  Layers,
  LayoutDashboard,
  LayoutGrid,
  List,
  Pause,
  Play,
  RefreshCw,
  Search,
  ShieldCheck,
  Sparkles,
  UserRound,
  Volume2,
} from 'lucide-react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { EmoteReactionBar, type EmoteReactionUpdate } from '../../components/platform/EmoteReactionBar';
import { PlatformUserAvatar } from '../../components/platform/PlatformUserAvatar';
import { useTranslation } from '../../i18n';
import { openPlatformAuthModal, usePlatformAccount } from '../../shared/platformAccountClient';
import { assetUrl } from '../../shared/runtime';
import {
  WORKSHOP_CATEGORIES,
  WORKSHOP_CHANNEL_FILTER_OPTIONS,
  compareModsByHeat,
  fetchWorkshopMods,
  formatModBytes,
  formatWorkshopChannelName,
  installKindLabel,
  modPlatformSummaryBadge,
  modSupportsChannelFilter,
  readCachedWorkshopMods,
  sanitizeWorkshopPlatforms,
  workshopAssetUrl,
  type WorkshopCategory,
  type WorkshopModItem,
} from '../../shared/workshopClient';
import { getCategoryVisualMeta, getLauncherModuleMeta } from '../launcher/launcherModMeta';
import { useAtelierContext } from './AtelierWorkshopLayout';

type ModWithDates = WorkshopModItem & { createdAt?: string; updatedAt?: string };
type SortKind = 'heat' | 'downloads' | 'updated' | 'created' | 'size';

const PAGE_SIZE_OPTIONS = [12, 24, 48] as const;

const FORMAT_OPTIONS = [
  { id: 'all', labelZh: '全部格式', labelEn: 'All Formats' },
  { id: 'xspkg', labelZh: '.xspkg 扩展包', labelEn: '.xspkg Package' },
  { id: 'native_config', labelZh: '独立 Mod (免框架)', labelEn: 'Standalone (No Core)' },
  { id: 'bundle_mod', labelZh: 'Bundle 替换', labelEn: 'Bundle Mod' },
  { id: 'external_archive', labelZh: '外部整包', labelEn: 'External Archive' },
];

const SORT_OPTIONS: Array<{ id: SortKind; labelZh: string; labelEn: string }> = [
  { id: 'heat', labelZh: '按综合热度', labelEn: 'Relevance / Heat' },
  { id: 'downloads', labelZh: '按下载最多', labelEn: 'Most Downloads' },
  { id: 'updated', labelZh: '按最近更新', labelEn: 'Recently Updated' },
  { id: 'created', labelZh: '按最新发布', labelEn: 'Newest' },
  { id: 'size', labelZh: '按文件体积', labelEn: 'File Size' },
];

const CORE_MANIFEST_BASE =
  'https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/assets/launcher-runtime';
const FALLBACK_PC_CORE_LABEL = 'r8.81';
const FALLBACK_ANDROID_CORE_LABEL = 'preview8.84';

function formatShortCoreTag(raw: unknown, fallback: string): string {
  if (typeof raw !== 'string') return fallback;
  const s = raw.trim();
  const m = s.match(/(r\d+\.\d+|preview\d+\.\d+)$/i);
  return m ? m[1] : fallback;
}

function parseTimeMs(val?: string | null): number {
  if (!val) return 0;
  const ms = Date.parse(val);
  return Number.isFinite(ms) ? ms : 0;
}

function formatDateLabel(item: ModWithDates, zh: boolean): string {
  const ms =
    parseTimeMs(item.updatedAt) ||
    parseTimeMs(item.submittedAt) ||
    parseTimeMs(item.createdAt) ||
    0;
  if (!ms) return '';
  try {
    return new Date(ms).toLocaleDateString(zh ? 'zh-CN' : 'en-US', {
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
    });
  } catch {
    return '';
  }
}

export const AtelierHomePage: React.FC<{ initialScrollToExplorer?: boolean }> = ({
  initialScrollToExplorer = false,
}) => {
  const { locale } = useTranslation();
  const zh = locale === 'zh-CN';
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();
  const { user } = usePlatformAccount();
  const { fxEnabled, openLauncherModal } = useAtelierContext();

  const initialCacheRef = useRef(readCachedWorkshopMods());
  const [allItems, setAllItems] = useState<WorkshopModItem[]>(() => initialCacheRef.current?.items || []);
  const [counts, setCounts] = useState<Record<string, number>>(() => initialCacheRef.current?.counts || {});
  const [loading, setLoading] = useState(() => !(initialCacheRef.current?.items?.length));
  const [refreshing, setRefreshing] = useState(false);
  const [loadError, setLoadError] = useState('');
  const [failedPreviews, setFailedPreviews] = useState<Record<string, boolean>>({});
  const [mobileMenu, setMobileMenu] = useState<null | 'channel' | 'sort'>(null);
  const mobileMenuRef = useRef<HTMLDivElement | null>(null);
  const [coreLabels, setCoreLabels] = useState<{ pc: string; android: string }>({
    pc: FALLBACK_PC_CORE_LABEL,
    android: FALLBACK_ANDROID_CORE_LABEL,
  });

  useEffect(() => {
    if (!mobileMenu) return;
    const onPointerDown = (e: PointerEvent) => {
      if (mobileMenuRef.current && !mobileMenuRef.current.contains(e.target as Node)) {
        setMobileMenu(null);
      }
    };
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') setMobileMenu(null);
    };
    window.addEventListener('pointerdown', onPointerDown);
    window.addEventListener('keydown', onKeyDown);
    return () => {
      window.removeEventListener('pointerdown', onPointerDown);
      window.removeEventListener('keydown', onKeyDown);
    };
  }, [mobileMenu]);
  const hasItemsRef = useRef(allItems.length > 0);
  hasItemsRef.current = allItems.length > 0;

  useEffect(() => {
    let active = true;
    const loadCoreLabel = async (file: string, fallback: string): Promise<string> => {
      try {
        const res = await fetch(`${CORE_MANIFEST_BASE}/${file}?t=${Math.floor(Date.now() / 60000)}`, {
          cache: 'no-store',
        });
        if (!res.ok) return fallback;
        const data = (await res.json()) as { runtimeVersion?: unknown };
        return formatShortCoreTag(data?.runtimeVersion, fallback);
      } catch {
        return fallback;
      }
    };
    void Promise.all([
      loadCoreLabel('core-manifest.json', FALLBACK_PC_CORE_LABEL),
      loadCoreLabel('android-core-manifest.json', FALLBACK_ANDROID_CORE_LABEL),
    ]).then(([pc, android]) => {
      if (active) setCoreLabels({ pc, android });
    });
    return () => {
      active = false;
    };
  }, []);

  const officialModuleCount = useMemo(() => {
    const count = allItems.filter(
      (item) => item.id.startsWith('xingshu.launcher.') || Boolean(item.isOfficialSeed),
    ).length;
    return count > 0 ? count : 31;
  }, [allItems]);

  // Explorer filters synced cleanly with query params
  const categoryParam = (searchParams.get('category') || 'all') as WorkshopCategory;
  const channelParam = searchParams.get('channel') || 'ALL';
  const formatParam = searchParams.get('format') || 'all';
  const sortParam = (searchParams.get('sort') || 'heat') as SortKind;
  const qParam = searchParams.get('q') || '';
  const tagParam = (searchParams.get('tag') || '').trim();

  const [queryText, setQueryText] = useState(qParam);
  const [viewMode, setViewMode] = useState<'grid' | 'list'>('grid');
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState<number>(12);

  // 3D WAAPI Showcase Deck state
  const [deckIndex, setDeckIndex] = useState(0);
  const [mobileCarouselIdx, setMobileCarouselIdx] = useState(0);
  const [deckAutoPlay, setDeckAutoPlay] = useState(true);
  const showcaseWrapRef = useRef<HTMLDivElement | null>(null);
  const deckHoverRef = useRef(false);
  const deckRefs = useRef<Array<HTMLDivElement | null>>([]);
  const activeAnimsRef = useRef<Animation[]>([]);
  const suppressCardClickUntilRef = useRef(0);
  const dragOriginRef = useRef<{ down: boolean; x: number; y: number }>({ down: false, x: 0, y: 0 });
  const searchInputRef = useRef<HTMLInputElement | null>(null);
  const explorerRef = useRef<HTMLElement | null>(null);

  const loadMods = useCallback(async (opts?: { silent?: boolean }) => {
    const isSilent = Boolean(opts?.silent && hasItemsRef.current);
    if (!isSilent && !hasItemsRef.current) setLoading(true);
    setRefreshing(true);
    setLoadError('');
    try {
      const res = await fetchWorkshopMods('all', '');
      setAllItems(res.items || []);
      setCounts(res.counts || {});
    } catch (err) {
      if (!hasItemsRef.current) {
        setLoadError(err instanceof Error ? err.message : zh ? '加载工坊数据失败' : 'Failed to load workshop');
      }
    } finally {
      setLoading(false);
      setRefreshing(false);
    }
  }, [zh]);

  useEffect(() => {
    void loadMods({ silent: hasItemsRef.current });
  }, [loadMods, user?.id]);

  useEffect(() => {
    setQueryText(qParam);
  }, [qParam]);

  useEffect(() => {
    if (initialScrollToExplorer && explorerRef.current) {
      const timer = window.setTimeout(() => {
        explorerRef.current?.scrollIntoView({ behavior: 'smooth', block: 'start' });
      }, 80);
      return () => window.clearTimeout(timer);
    }
    return undefined;
  }, [initialScrollToExplorer]);

  const setFilterParam = useCallback(
    (patch: Record<string, string | null>) => {
      setPage(1);
      setSearchParams(
        (prev) => {
          const next = new URLSearchParams(prev);
          Object.entries(patch).forEach(([k, v]) => {
            if (!v || v === 'all' || v === 'ALL' || (k === 'sort' && v === 'heat')) {
              next.delete(k);
            } else {
              next.set(k, v);
            }
          });
          return next;
        },
        { replace: true },
      );
    },
    [setSearchParams],
  );

  // Featured Showcase Stack (top 5 mods prioritizing items with real previews + high heat)
  const featuredMods = useMemo(() => {
    const ranked = [...allItems].sort((a, b) => {
      const aImg = a.previewUrl && !failedPreviews[a.id] ? 1 : 0;
      const bImg = b.previewUrl && !failedPreviews[b.id] ? 1 : 0;
      if (aImg !== bImg) return bImg - aImg;
      return compareModsByHeat(a, b, zh ? 'zh-CN' : 'en');
    });
    return ranked.slice(0, 5);
  }, [allItems, failedPreviews, zh]);

  useEffect(() => {
    if (featuredMods.length > 0 && deckIndex >= featuredMods.length) {
      setDeckIndex(0);
    }
  }, [featuredMods.length, deckIndex]);

  const cancelDeckAnims = useCallback(() => {
    activeAnimsRef.current.forEach((a) => {
      try {
        a.cancel();
      } catch {
        // Ignore already finished animations.
      }
    });
    activeAnimsRef.current = [];
  }, []);

  const turnDeck = useCallback(
    (targetIdx: number, dir: 'next' | 'prev' | 'auto' = 'auto') => {
      const n = featuredMods.length;
      if (n <= 1) return;
      const nextIdx = ((targetIdx % n) + n) % n;
      if (nextIdx === deckIndex) return;

      cancelDeckAnims();
      const prevIdx = deckIndex;
      let resolvedDir = dir;
      if (resolvedDir === 'auto') {
        const fwd = (nextIdx - prevIdx + n) % n;
        const bwd = (prevIdx - nextIdx + n) % n;
        resolvedDir = fwd <= bwd ? 'next' : 'prev';
      }

      const reducedMotion =
        typeof window !== 'undefined' &&
        Boolean(window.matchMedia?.('(prefers-reduced-motion: reduce)').matches);

      setDeckIndex(nextIdx);
      if (!fxEnabled || reducedMotion) return;

      const duration = 480;
      const easing = 'cubic-bezier(0.22, 1, 0.36, 1)';

      if (resolvedDir === 'next') {
        const leaving = deckRefs.current[prevIdx];
        if (!leaving?.animate) return;
        leaving.style.zIndex = '10';
        const anim = leaving.animate(
          [
            { transform: 'translate3d(0, 0, 0) rotateY(0deg)', opacity: 1 },
            { transform: 'translate3d(-4px, -2px, 16px) rotateY(-88deg)', opacity: 1, offset: 0.46 },
            { transform: 'translate3d(-12px, 2px, -12px) rotateY(-132deg)', opacity: 0 },
          ],
          { duration, easing, fill: 'none' },
        );
        activeAnimsRef.current.push(anim);
        anim.onfinish = () => {
          leaving.style.zIndex = '';
        };
        anim.oncancel = () => {
          leaving.style.zIndex = '';
        };
      } else {
        const incoming = deckRefs.current[nextIdx];
        if (!incoming?.animate) return;
        incoming.style.zIndex = '10';
        const anim = incoming.animate(
          [
            { transform: 'translate3d(-12px, 2px, -12px) rotateY(-132deg)', opacity: 0 },
            { transform: 'translate3d(-4px, -2px, 18px) rotateY(-88deg)', opacity: 0.96, offset: 0.45 },
            { transform: 'translate3d(0, 0, 0) rotateY(0deg)', opacity: 1 },
          ],
          { duration, easing, fill: 'none' },
        );
        activeAnimsRef.current.push(anim);
        anim.onfinish = () => {
          incoming.style.zIndex = '';
        };
        anim.oncancel = () => {
          incoming.style.zIndex = '';
        };
      }
    },
    [cancelDeckAnims, deckIndex, featuredMods.length, fxEnabled],
  );

  // Auto-flip showcase deck every 5s (pauses on hover, open emote picker, drag, or hidden tab)
  useEffect(() => {
    if (!deckAutoPlay || featuredMods.length <= 1) return;
    const timer = window.setInterval(() => {
      if (document.hidden || deckHoverRef.current || dragOriginRef.current.down) return;
      if (showcaseWrapRef.current?.querySelector('.mr-emote-bar.is-open')) return;
      turnDeck(deckIndex + 1, 'next');
    }, 5000);
    return () => window.clearInterval(timer);
  }, [deckAutoPlay, deckIndex, featuredMods.length, turnDeck]);

  // Keyboard shortcuts: '/' searches, Left/Right turns showcase deck
  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      const tag = document.activeElement?.tagName || '';
      if (['INPUT', 'TEXTAREA', 'SELECT'].includes(tag)) return;
      if (e.key === '/') {
        e.preventDefault();
        searchInputRef.current?.focus();
      } else if (e.key === 'ArrowLeft') {
        e.preventDefault();
        turnDeck(deckIndex - 1, 'prev');
      } else if (e.key === 'ArrowRight') {
        e.preventDefault();
        turnDeck(deckIndex + 1, 'next');
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [deckIndex, turnDeck]);

  const handleReactionUpdated = useCallback((modId: string, next: EmoteReactionUpdate) => {
    setAllItems((prev) =>
      prev.map((row) =>
        row.id === modId
          ? {
              ...row,
              reactions: next.reactions,
              reactionTotal: next.reactionTotal,
              viewerState: row.viewerState
                ? {
                    ...row.viewerState,
                    viewerEmoteId: next.viewerEmoteId,
                    viewerEmoteIds: next.viewerEmoteIds ?? (next.viewerEmoteId ? [next.viewerEmoteId] : []),
                  }
                : undefined,
            }
          : row,
      ),
    );
  }, []);

  // Filtered + Sorted Lobby Mods
  const filteredMods = useMemo(() => {
    const q = queryText.trim().toLowerCase();
    const list = allItems.filter((item) => {
      if (categoryParam !== 'all') {
        const matchesCat =
          item.category === categoryParam ||
          (item.secondaryCategories || []).includes(categoryParam);
        if (!matchesCat) return false;
      }
      if (channelParam !== 'ALL' && !modSupportsChannelFilter(item, channelParam)) {
        return false;
      }
      if (formatParam !== 'all' && item.installKind !== formatParam) {
        return false;
      }
      if (tagParam) {
        const tagLower = tagParam.toLowerCase();
        const tagPool = [
          ...(item.tags || []),
          item.categoryLabel || '',
          installKindLabel(item.installKind),
        ].map((t) => String(t || '').trim().toLowerCase());
        if (!tagPool.some((t) => t === tagLower || t.includes(tagLower))) {
          return false;
        }
      }
      if (q) {
        const hay = `${item.name} ${item.author} ${item.description} ${(item.tags || []).join(' ')} ${item.categoryLabel} ${item.id}`.toLowerCase();
        if (!hay.includes(q)) return false;
      }
      return true;
    });

    const sorted = [...list];
    if (sortParam === 'downloads') {
      sorted.sort((a, b) => (b.downloads ?? 0) - (a.downloads ?? 0));
    } else if (sortParam === 'updated') {
      sorted.sort(
        (a, b) =>
          parseTimeMs((b as ModWithDates).updatedAt || b.submittedAt) -
          parseTimeMs((a as ModWithDates).updatedAt || a.submittedAt),
      );
    } else if (sortParam === 'created') {
      sorted.sort(
        (a, b) =>
          parseTimeMs((b as ModWithDates).createdAt || b.submittedAt) -
          parseTimeMs((a as ModWithDates).createdAt || a.submittedAt),
      );
    } else if (sortParam === 'size') {
      sorted.sort((a, b) => (a.sizeBytes ?? 0) - (b.sizeBytes ?? 0));
    } else {
      sorted.sort((a, b) => compareModsByHeat(a, b, zh ? 'zh-CN' : 'en'));
    }
    return sorted;
  }, [allItems, categoryParam, channelParam, formatParam, tagParam, queryText, sortParam, zh]);

  const totalPages = Math.max(1, Math.ceil(filteredMods.length / pageSize));
  const safePage = Math.min(page, totalPages);
  const pagedMods = useMemo(() => {
    const start = (safePage - 1) * pageSize;
    return filteredMods.slice(start, start + pageSize);
  }, [filteredMods, pageSize, safePage]);

  const renderArtworkStage = (item: WorkshopModItem, variant: 'is-deck' | 'is-card') => {
    const previewSrc =
      item.previewUrl && !failedPreviews[item.id] ? workshopAssetUrl(item.previewUrl) : '';
    const isOfficial = item.id.startsWith('xingshu.launcher.');
    const visual = isOfficial ? getLauncherModuleMeta(item.id) : getCategoryVisualMeta(item.category);
    const Icon = visual.Icon;

    return (
      <div className={`at-art-stage ${variant}`}>
        {previewSrc ? (
          <>
            <img className="at-art-backdrop" src={previewSrc} alt="" loading="lazy" />
            <div className="at-art-fg">
              <div className="at-art-thumb">
                <img
                  src={previewSrc}
                  alt={item.name}
                  loading="lazy"
                  onError={() => setFailedPreviews((prev) => ({ ...prev, [item.id]: true }))}
                />
              </div>
            </div>
          </>
        ) : (
          <div
            className="at-art-fg"
            style={{
              background: `linear-gradient(135deg, ${visual.accentBg}, transparent 85%)`,
            }}
          >
            <div
              className="at-art-thumb"
              style={{
                background: visual.accentBg,
                color: visual.accentFg,
                borderColor: visual.accentBorder,
              }}
            >
              <Icon size={variant === 'is-deck' ? 42 : 34} />
            </div>
          </div>
        )}
        <span className="at-art-corner atelier-tnum">
          {isOfficial
            ? item.installKind === 'native_config'
              ? 'OFFICIAL NATIVE'
              : 'OFFICIAL .XSPKG'
            : item.categoryLabel}
        </span>
      </div>
    );
  };

  return (
    <div>
      {/* ==================== HERO ==================== */}
      <section className="at-hero">
        <div>
          <div className="at-hero-logo-block">
            <img
              src={assetUrl(zh ? 'brand/astral-party-logo-zh.png' : 'brand/astral-party-logo-en.png')}
              alt={zh ? '星引擎 PARTY 官方标志' : 'Astral Party Logo'}
              className="at-hero-logo-img"
            />
          </div>

          <div className="at-baseline-pill" style={{ marginBottom: 16 }}>
            <span className="at-live-dot" />
            <span className="at-baseline-desktop">
              {zh ? '吉星派对' : 'Astral Party'}{' '}
              <strong className="atelier-tnum">v3.3.0</strong> ·{' '}
              {zh ? '资源' : 'Res'} <span className="atelier-tnum">160</span> ·{' '}
              {zh ? '核心' : 'Core'} <strong className="atelier-tnum">{coreLabels.pc} / {coreLabels.android}</strong>
            </span>
            <span className="at-baseline-mobile">
              {zh ? '吉星派对' : 'Astral Party'}{' '}
              <strong className="atelier-tnum">v3.3.0</strong> ·{' '}
              <strong className="atelier-tnum">{allItems.length || 32}</strong> {zh ? '件模组' : 'Mods'}
            </span>
          </div>

          <h1 className="at-hero-title">
            {zh ? '汇聚《吉星派对》' : 'Curated Mods for'}
            <br />
            <span className="accent-word">{zh ? '开源模组' : 'Astral Party'}</span>
            {zh ? '与实用扩展' : ' & Utilities'}
          </h1>

          <p className="at-hero-lead">
            {zh
              ? `汇聚 ${officialModuleCount} 项官方可插拔模块（含免框架原版立绘反和谐）与社区立绘、全卡面汉化、全曲库 BGM 整合包。无需离开大厅即可直接点选游戏表情包表态，支持多版本详情浏览与 SHA-256 核验直装。`
              : `Explore ${officialModuleCount} official modules (including framework-free original artwork), card packs, character skins, and voice mods with live lobby sticker reactions and SHA-256 verification.`}
          </p>

          <div className="at-hero-ctas">
            <button
              type="button"
              className="at-btn-rose at-btn-lg"
              data-cursor="action"
              onClick={() => explorerRef.current?.scrollIntoView({ behavior: 'smooth' })}
            >
              <Compass size={16} />
              <span>{zh ? '探索工坊模组' : 'Discover Mods'}</span>
              <ArrowRight size={15} />
            </button>

            {user ? (
              <Link to="/account" className="at-btn-secondary at-desktop-only-cta" data-cursor="action">
                <LayoutDashboard size={15} />
                <span>{zh ? '前往仪表板' : 'Dashboard'}</span>
              </Link>
            ) : (
              <button
                type="button"
                className="at-btn-secondary at-desktop-only-cta"
                data-cursor="action"
                onClick={() => openPlatformAuthModal('login')}
              >
                <UserRound size={15} />
                <span>{zh ? '登录平台账号' : 'Sign In'}</span>
              </button>
            )}

            <button
              type="button"
              className="at-btn-secondary"
              data-cursor="action"
              onClick={openLauncherModal}
            >
              <Download size={15} />
              <span>{zh ? '获取双端启动器' : 'Get App'}</span>
            </button>

            <Link to="/bot" className="at-btn-secondary at-mobile-only-cta" data-cursor="action">
              <Bot size={15} style={{ color: 'var(--at-cobalt)' }} />
              <span>{zh ? '星枢 QQ Bot' : 'XingShu Bot'}</span>
            </Link>
          </div>

          <div className="at-hero-stats">
            <div className="at-stat-item">
              <strong className="atelier-tnum">{allItems.length || '—'}<em className="at-stat-unit"> 件</em></strong>
              <span className="at-stat-label-desktop">{zh ? '线上实时收录模组' : 'Live Workshop Mods'}</span>
              <span className="at-stat-label-mobile">{zh ? '模组' : 'Mods'}</span>
            </div>
            <div className="at-stat-item is-rose">
              <strong className="atelier-tnum">{officialModuleCount}<em className="at-stat-unit"> 项</em></strong>
              <span className="at-stat-label-desktop">{zh ? '官方清单动态热更模块' : 'Official Dynamic Modules'}</span>
              <span className="at-stat-label-mobile">{zh ? '官方模块' : 'Official'}</span>
            </div>
            <div className="at-stat-item">
              <strong className="atelier-tnum">5<em className="at-stat-unit"> 渠道</em></strong>
              <span className="at-stat-label-desktop">{zh ? 'PC 四服 & 安卓 PE' : 'PC & Android PE'}</span>
              <span className="at-stat-label-mobile">{zh ? '渠道' : 'Channels'}</span>
            </div>
            <div className="at-stat-item is-indigo">
              <strong className="atelier-tnum">SHA-256</strong>
              <span className="at-stat-label-desktop">{zh ? '全包体校验零损还原' : 'Verified Packages'}</span>
              <span className="at-stat-label-mobile">{zh ? '校验' : 'Verified'}</span>
            </div>
          </div>
        </div>

        {/* Hero Right: GPU Zero-Lag WAAPI 3D Page-Flip Showcase Deck */}
        <div
          ref={showcaseWrapRef}
          className="at-showcase-wrap"
          onMouseEnter={() => {
            deckHoverRef.current = true;
          }}
          onMouseLeave={() => {
            deckHoverRef.current = false;
          }}
        >
          <div
            className="at-deck-stage"
            data-cursor="drag"
            aria-label={zh ? '精选推荐翻页画册（支持拖拽或方向键翻页）' : 'Featured Page-Flip Showcase'}
            onPointerDown={(e) => {
              if (e.button !== 0) return;
              dragOriginRef.current = { down: true, x: e.clientX, y: e.clientY };
            }}
            onPointerUp={(e) => {
              const orig = dragOriginRef.current;
              if (!orig.down) return;
              dragOriginRef.current.down = false;
              const dx = e.clientX - orig.x;
              const dy = e.clientY - orig.y;
              if (Math.abs(dx) > 44 && Math.abs(dx) > Math.abs(dy) * 1.15) {
                suppressCardClickUntilRef.current = performance.now() + 260;
                turnDeck(dx < 0 ? deckIndex + 1 : deckIndex - 1, dx < 0 ? 'next' : 'prev');
              }
            }}
            onPointerCancel={() => {
              dragOriginRef.current.down = false;
            }}
          >
            {featuredMods.length === 0 && loading && (
              <div className="at-skeleton-deck" aria-hidden="true">
                <div className="at-skel-art" />
                <div className="at-skel-line" style={{ width: '42%', height: 14 }} />
                <div className="at-skel-line" style={{ width: '78%', height: 20 }} />
                <div className="at-skel-line" style={{ width: '92%', height: 13 }} />
                <div className="at-skel-line" style={{ width: '66%', height: 13 }} />
              </div>
            )}
            {featuredMods.map((mod, idx) => {
              const n = featuredMods.length;
              const relPos = (idx - deckIndex + n) % n;
              const toneCls =
                mod.category === 'skin' ? 'rose' : mod.category === 'card' ? 'gold' : '';
              const badge = modPlatformSummaryBadge(mod, zh);
              return (
                <article
                  key={mod.id}
                  ref={(node) => {
                    deckRefs.current[idx] = node as HTMLDivElement | null;
                  }}
                  className="at-deck-card"
                  data-pos={String(relPos)}
                  onClick={() => {
                    if (performance.now() < suppressCardClickUntilRef.current) return;
                    if (relPos === 0) {
                      navigate(`/mod/${encodeURIComponent(mod.slug || mod.id)}`);
                    } else {
                      turnDeck(idx, 'auto');
                    }
                  }}
                >
                  <div className="at-deck-face at-deck-face-front">
                    {renderArtworkStage(mod, 'is-deck')}
                    <div className="at-deck-meta">
                      <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 8 }}>
                        <span className={`at-deck-kicker ${toneCls}`}>{mod.categoryLabel}</span>
                        <span className="atelier-tnum" style={{ fontSize: 12, color: 'var(--at-ink-muted)' }}>
                          v{mod.version || '1.0.0'}
                          {mod.sizeBytes > 0
                            ? ` · ${formatModBytes(mod.sizeBytes)}`
                            : mod.installKind === 'native_config'
                              ? zh ? ' · 免框架原生' : ' · Native'
                              : ''}
                          {badge ? ` · ${badge}` : ''}
                        </span>
                      </div>
                      <h3 title={mod.name}>{mod.name}</h3>
                      <p title={mod.description}>{mod.description}</p>

                      {/* Directly clickable EmoteReactionBar inside top showcase card */}
                      <div
                        style={{ marginBottom: 8 }}
                        onClick={(e) => e.stopPropagation()}
                      >
                        <EmoteReactionBar
                          modId={mod.id}
                          reactions={mod.reactions}
                          reactionTotal={mod.reactionTotal}
                          viewerEmoteId={mod.viewerState?.viewerEmoteId}
                          viewerEmoteIds={mod.viewerState?.viewerEmoteIds}
                          mode="card"
                          onUpdated={(next) => handleReactionUpdated(mod.id, next)}
                        />
                      </div>

                      <div className="at-deck-bottom">
                        <span>
                          {mod.author} · <span className="atelier-tnum">{mod.downloads ?? 0}</span>{' '}
                          {zh ? '次下载' : 'downloads'}
                        </span>
                        <span style={{ color: 'var(--at-cobalt)', fontWeight: 700 }}>
                          {zh ? '查看详情 →' : 'View details →'}
                        </span>
                      </div>
                    </div>
                  </div>

                  <div className="at-deck-face at-deck-face-back" aria-hidden="true">
                    <div className="at-deck-back-frame">
                      <svg width="40" height="40" viewBox="0 0 24 24" fill="none">
                        <path
                          d="M12 2L14.3 9.7L22 12L14.3 14.3L12 22L9.7 14.3L2 12L9.7 9.7L12 2Z"
                          stroke="var(--at-rose)"
                          strokeWidth="1.5"
                          fill="var(--at-rose-soft)"
                        />
                      </svg>
                      <span>XINGSHU WORKSHOP · NO.0{idx + 1}</span>
                      <strong>{mod.name}</strong>
                    </div>
                  </div>
                </article>
              );
            })}
          </div>

          <div className="at-deck-controls">
            <div style={{ display: 'flex', alignItems: 'center', gap: 12 }}>
              <div className="at-deck-dots">
                {featuredMods.map((mod, idx) => (
                  <button
                    key={mod.id}
                    type="button"
                    className={`at-deck-dot ${idx === deckIndex ? 'is-active' : ''}`}
                    title={mod.name}
                    onClick={() => turnDeck(idx, 'auto')}
                  />
                ))}
              </div>
              <span className="atelier-tnum" style={{ fontFamily: 'monospace', fontSize: 12, color: 'var(--at-ink-muted)' }}>
                {featuredMods.length > 0
                  ? `${String(deckIndex + 1).padStart(2, '0')} / ${String(featuredMods.length).padStart(2, '0')}`
                  : '00 / 00'}
              </span>
            </div>
            <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
              <button
                type="button"
                className="at-circle-btn"
                title={
                  deckAutoPlay
                    ? zh
                      ? '暂停自动翻页'
                      : 'Pause auto-flip'
                    : zh
                      ? '开启自动翻页'
                      : 'Resume auto-flip'
                }
                aria-label={deckAutoPlay ? (zh ? '暂停自动翻页' : 'Pause auto-flip') : zh ? '开启自动翻页' : 'Resume auto-flip'}
                aria-pressed={deckAutoPlay}
                data-cursor="action"
                onClick={() => setDeckAutoPlay((v) => !v)}
              >
                {deckAutoPlay ? <Pause size={13} /> : <Play size={13} />}
              </button>
              <button
                type="button"
                className="at-circle-btn"
                title={zh ? '上一页 (←)' : 'Previous (←)'}
                data-cursor="action"
                onClick={() => turnDeck(deckIndex - 1, 'prev')}
              >
                <ChevronLeft size={16} />
              </button>
              <button
                type="button"
                className="at-circle-btn"
                title={zh ? '下一页 (→)' : 'Next (→)'}
                data-cursor="action"
                onClick={() => turnDeck(deckIndex + 1, 'next')}
              >
                <ChevronRight size={16} />
              </button>
            </div>
          </div>
        </div>
      </section>

      {/* ==================== STITCH MOBILE HORIZONTAL FEATURED CAROUSEL (<= 768px) ==================== */}
      {featuredMods.length > 0 && (
        <section className="at-mobile-featured" aria-label={zh ? '精选推荐' : 'Featured Mods'}>
          <div className="at-mobile-sec-head">
            <h2>{zh ? '精选推荐' : 'Featured'}</h2>
            <span className="atelier-tnum">
              {String(mobileCarouselIdx + 1).padStart(2, '0')} / {String(featuredMods.length).padStart(2, '0')}
            </span>
          </div>
          <div
            className="at-mobile-carousel"
            onScroll={(e) => {
              const el = e.currentTarget;
              const cardW = el.clientWidth * 0.86;
              if (cardW > 0) {
                const idx = Math.max(0, Math.min(featuredMods.length - 1, Math.round(el.scrollLeft / cardW)));
                if (idx !== mobileCarouselIdx) setMobileCarouselIdx(idx);
              }
            }}
          >
            {featuredMods.map((mod) => {
              const modUrl = `/mod/${encodeURIComponent(mod.slug || mod.id)}`;
              const reactTotal =
                mod.reactionTotal ??
                (mod.reactions || []).reduce((acc, r) => acc + (r.count || 0), 0);
              return (
                <article
                  key={`mf-${mod.id}`}
                  className="at-mf-card"
                  onClick={() => navigate(modUrl)}
                >
                  <div className="at-mf-art">
                    {renderArtworkStage(mod, 'is-deck')}
                    <span className="at-mf-cat-badge">{mod.categoryLabel}</span>
                  </div>
                  <div className="at-mf-body">
                    <h3>{mod.name}</h3>
                    <p>{mod.description}</p>
                    <div className="at-mf-meta-pills">
                      <span className="at-mf-pill atelier-tnum">
                        <Heart size={11} className="is-rose" />
                        <span>{reactTotal}</span>
                      </span>
                      <span className="at-mf-pill">
                        <ShieldCheck size={11} className="is-indigo" />
                        <span>{zh ? '已校验' : 'Verified'}</span>
                      </span>
                    </div>
                    <div className="at-mf-foot">
                      <span className="atelier-tnum">
                        <Download size={12} />
                        <span>{mod.downloads ?? 0} {zh ? '次下载' : 'DLs'}</span>
                      </span>
                      <Link
                        to={modUrl}
                        className="at-mf-link"
                        onClick={(e) => e.stopPropagation()}
                      >
                        <span>{zh ? '查看' : 'View'}</span>
                        <ArrowRight size={13} />
                      </Link>
                    </div>
                  </div>
                </article>
              );
            })}
          </div>
        </section>
      )}

      {/* ==================== ASYMMETRIC BENTO PILLARS & QUICK CATEGORY ==================== */}
      <section className="at-pillars">
        <article className="at-pillar-card is-lead">
          <div className="at-pillar-num">
            <span>PILLAR · 01</span>
            <span className="at-pillar-spec-tag is-rose">{zh ? '.xspkg / 免框架' : '.xspkg / Native'}</span>
          </div>
          <h3>{zh ? `${officialModuleCount} 项现行官方模块动态下发` : `${officialModuleCount} Official Dynamic Modules`}</h3>
          <p>
            {zh
              ? '升级独立核心框架引擎 v2（零 Mod 纯净启动 + 第三方 DLL 插件隔离加载）：涵盖手牌监视、组队开黑查询、怪物状态、防御闪避提示助手、懒人助手与免框架原版立绘反和谐等细粒独立模块，按需启停互不绑定。'
              : 'Independent Core Engine v2 (clean zero-mod boot + isolated external plugin loader) powering 31 granular official modules including Hand Monitor, Party Detector, Monster Status, Defense Helper, and framework-free Original Artwork.'}
          </p>
          <div className="at-pillar-chips">
            <span className="at-pillar-chip">{zh ? '独立插件引擎 v2' : 'Plugin Engine v2'}</span>
            <span className="at-pillar-chip">{zh ? '组队查询 · 怪物状态' : 'Party & Monster HUD'}</span>
            <span className="at-pillar-chip">{zh ? '无损客户端注入' : 'Lossless Injection'}</span>
          </div>
        </article>
        <article className="at-pillar-card">
          <div className="at-pillar-num">
            <span>PILLAR · 02</span>
            <span className="at-pillar-spec-tag is-indigo">{zh ? 'SHA-256 验真' : 'SHA-256'}</span>
          </div>
          <h3>{zh ? '3.3.0 脚本容器与 PE modimg 对齐' : 'v3.3.0 Container & PE modimg'}</h3>
          <p>{zh ? '社区立绘、卡面、走路动画与 BGM 整合包经服务端审核入库，自动匹配多端变体，杜绝黑屏闪退。' : 'Curated multi-variant PC bundles & Android modimg packs verified by server.'}</p>
          <div className="at-pillar-foot-note is-indigo">
            <ShieldCheck size={14} />
            <span>{zh ? '100% 格式自动化兼容' : '100% Format Verified'}</span>
          </div>
        </article>
        <article className="at-pillar-card">
          <div className="at-pillar-num">
            <span>PILLAR · 03</span>
            <span className="at-pillar-spec-tag">{zh ? 'PC · PE 双端' : 'PC · PE'}</span>
          </div>
          <h3>{zh ? '大厅游戏表情包直点表态' : 'Direct Lobby Sticker Reactions'}</h3>
          <p>{zh ? '无需点进详情页，在工坊大厅与推荐翻页卡上即可直接使用《吉星派对》角色表情包表态，并支持双端启动器零门槛直装。' : 'React directly from any lobby card with official stickers and one-click install.'}</p>
          <div className="at-pillar-foot-note">
            <Download size={14} />
            <span>{zh ? '自动建立原始文件备份' : 'Auto Vanilla Backup'}</span>
          </div>
        </article>
      </section>

      <div className="at-quick-cats">
        {[
          { id: 'optimization', label: zh ? '功能优化 (官方模块)' : 'Optimizations', icon: Sparkles, bg: 'var(--at-cobalt-soft)', fg: 'var(--at-cobalt)' },
          { id: 'skin', label: zh ? '角色皮肤' : 'Character Skins', icon: Blocks, bg: 'var(--at-rose-soft)', fg: 'var(--at-rose)' },
          { id: 'card', label: zh ? '卡牌替换' : 'Card Replacers', icon: Layers, bg: 'var(--at-gold-soft)', fg: 'var(--at-gold)' },
          { id: 'voice_vfx', label: zh ? '语音 · 特效' : 'Voice & VFX', icon: Volume2, bg: 'var(--at-mint-soft)', fg: 'var(--at-mint)' },
        ].map((c) => {
          const CIcon = c.icon;
          const cnt = counts[c.id] ?? allItems.filter((m) => m.category === c.id).length;
          return (
            <button
              key={c.id}
              type="button"
              className={`at-cat-card ${categoryParam === c.id ? 'is-active' : ''}`}
              onClick={() => {
                setFilterParam({ category: categoryParam === c.id ? 'all' : c.id });
                explorerRef.current?.scrollIntoView({ behavior: 'smooth' });
              }}
            >
              <div className="at-cat-icon" style={{ background: c.bg, color: c.fg }}>
                <CIcon size={19} />
              </div>
              <div>
                <strong style={{ display: 'block', fontSize: 14.5 }}>{c.label}</strong>
                <span className="atelier-tnum" style={{ fontSize: 12, color: 'var(--at-ink-muted)' }}>
                  {cnt} {zh ? '个模组' : 'mods'}
                </span>
              </div>
            </button>
          );
        })}
      </div>

      {/* ==================== LOBBY MOD EXPLORER (FULL PARITY) ==================== */}
      <section id="atelier-explorer" ref={explorerRef}>
        <div className="at-explorer-head">
          <div>
            <div className="at-explorer-title-row">
              <h2>{zh ? '工坊全部模组大厅' : 'Workshop Catalog'}</h2>
              <span className="at-archive-stamp">ARCHIVE</span>
            </div>
            <p className="atelier-tnum" style={{ margin: '4px 0 0', fontSize: 13.5, color: 'var(--at-ink-secondary)' }}>
              {loading
                ? zh ? '正在从线上星枢工坊拉取实时清单…' : 'Loading workshop catalog…'
                : zh
                  ? `共匹配 ${filteredMods.length} / ${allItems.length} 项资源 · 在卡片底部可直接点击角色表情回应`
                  : `Showing ${filteredMods.length} / ${allItems.length} resources · React directly from any card`}
            </p>
          </div>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <button
              type="button"
              className="at-icon-pill"
              onClick={() => void loadMods()}
              title={zh ? '刷新工坊清单' : 'Refresh'}
              data-cursor="action"
            >
              <RefreshCw size={13} className={refreshing ? 'at-spin' : undefined} />
              <span>{refreshing && !loading ? (zh ? '同步中' : 'Syncing') : zh ? '刷新' : 'Refresh'}</span>
            </button>
            <div className="at-view-switcher" role="group" aria-label={zh ? '视图切换' : 'View mode'}>
              <button
                type="button"
                className={`at-view-switch-btn ${viewMode === 'grid' ? 'is-active' : ''}`}
                onClick={() => setViewMode('grid')}
                title={zh ? '画廊网格视图' : 'Grid view'}
                data-cursor="action"
              >
                <LayoutGrid size={15} />
              </button>
              <button
                type="button"
                className={`at-view-switch-btn ${viewMode === 'list' ? 'is-active' : ''}`}
                onClick={() => setViewMode('list')}
                title={zh ? '紧凑列表视图' : 'List view'}
                data-cursor="action"
              >
                <List size={15} />
              </button>
            </div>
          </div>
        </div>

        <div className="at-filter-bar">
          <div className="at-filter-row">
            <div className="at-pill-group">
              {WORKSHOP_CATEGORIES.map((c) => {
                const cnt =
                  c.id === 'all'
                    ? allItems.length
                    : counts[c.id] ?? allItems.filter((m) => m.category === c.id).length;
                return (
                  <button
                    key={c.id}
                    type="button"
                    className={`at-chip ${categoryParam === c.id ? 'is-active' : ''}`}
                    onClick={() => setFilterParam({ category: c.id })}
                  >
                    <span>{zh ? c.labelZh : c.labelEn}</span>
                    <span className="atelier-tnum" style={{ opacity: 0.78 }}>{cnt}</span>
                  </button>
                );
              })}
            </div>

            <div className="at-filter-tools">
              <div className={`at-search-wrap ${queryText.trim() ? 'has-query' : ''}`}>
                <Search size={14} />
                <input
                  ref={searchInputRef}
                  type="search"
                  className="at-search-input"
                  value={queryText}
                  onChange={(e) => {
                    const v = e.target.value;
                    setQueryText(v);
                    setFilterParam({ q: v.trim() || null });
                  }}
                  placeholder={zh ? '搜索名称 / 作者 / 标签…' : 'Search name, author, tag…'}
                />
                <kbd className="at-search-kbd" aria-hidden="true">/</kbd>
              </div>

              <div className="at-mobile-select-row" ref={mobileMenuRef}>
                <div className={`at-mselect ${mobileMenu === 'channel' ? 'is-open' : ''}`}>
                  <button
                    type="button"
                    className={`at-mselect-trigger ${channelParam !== 'ALL' ? 'has-filter' : ''}`}
                    aria-haspopup="listbox"
                    aria-expanded={mobileMenu === 'channel'}
                    aria-label={zh ? '按渠道筛选' : 'Filter by channel'}
                    onClick={() => setMobileMenu((cur) => (cur === 'channel' ? null : 'channel'))}
                  >
                    <span className="at-mselect-label">
                      {channelParam === 'ALL'
                        ? zh ? '全部渠道' : 'All Channels'
                        : (() => {
                            const found = WORKSHOP_CHANNEL_FILTER_OPTIONS.find((ch) => ch.id === channelParam);
                            return found ? (zh ? found.labelZh : found.labelEn) : channelParam;
                          })()}
                    </span>
                    <ChevronDown size={14} className="at-mselect-caret" />
                  </button>
                  {mobileMenu === 'channel' && (
                    <div className="at-mselect-menu" role="listbox">
                      <button
                        type="button"
                        role="option"
                        aria-selected={channelParam === 'ALL'}
                        className={`at-mselect-opt ${channelParam === 'ALL' ? 'is-active' : ''}`}
                        onClick={() => {
                          setFilterParam({ channel: 'ALL' });
                          setMobileMenu(null);
                        }}
                      >
                        <span>{zh ? '全部渠道' : 'All Channels'}</span>
                        {channelParam === 'ALL' && <Check size={14} />}
                      </button>
                      {WORKSHOP_CHANNEL_FILTER_OPTIONS.map((ch) => {
                        const active = channelParam === ch.id;
                        return (
                          <button
                            key={ch.id}
                            type="button"
                            role="option"
                            aria-selected={active}
                            className={`at-mselect-opt ${active ? 'is-active' : ''}`}
                            onClick={() => {
                              setFilterParam({ channel: ch.id });
                              setMobileMenu(null);
                            }}
                          >
                            <span>{zh ? ch.labelZh : ch.labelEn}</span>
                            {active && <Check size={14} />}
                          </button>
                        );
                      })}
                    </div>
                  )}
                </div>

                <div className={`at-mselect is-right ${mobileMenu === 'sort' ? 'is-open' : ''}`}>
                  <button
                    type="button"
                    className="at-mselect-trigger"
                    aria-haspopup="listbox"
                    aria-expanded={mobileMenu === 'sort'}
                    aria-label={zh ? '排序方式' : 'Sort'}
                    onClick={() => setMobileMenu((cur) => (cur === 'sort' ? null : 'sort'))}
                  >
                    <span className="at-mselect-label">
                      {(() => {
                        const found = SORT_OPTIONS.find((s) => s.id === sortParam);
                        return found ? (zh ? found.labelZh : found.labelEn) : zh ? '按综合热度' : 'Relevance';
                      })()}
                    </span>
                    <ChevronDown size={14} className="at-mselect-caret" />
                  </button>
                  {mobileMenu === 'sort' && (
                    <div className="at-mselect-menu" role="listbox">
                      {SORT_OPTIONS.map((s) => {
                        const active = sortParam === s.id;
                        return (
                          <button
                            key={s.id}
                            type="button"
                            role="option"
                            aria-selected={active}
                            className={`at-mselect-opt ${active ? 'is-active' : ''}`}
                            onClick={() => {
                              setFilterParam({ sort: s.id });
                              setMobileMenu(null);
                            }}
                          >
                            <span>{zh ? s.labelZh : s.labelEn}</span>
                            {active && <Check size={14} />}
                          </button>
                        );
                      })}
                    </div>
                  )}
                </div>
              </div>

              <select
                className="at-select at-desktop-format-select"
                value={formatParam}
                onChange={(e) => setFilterParam({ format: e.target.value })}
                aria-label={zh ? '按格式筛选' : 'Filter by format'}
              >
                {FORMAT_OPTIONS.map((f) => (
                  <option key={f.id} value={f.id}>
                    {zh ? f.labelZh : f.labelEn}
                  </option>
                ))}
              </select>

              <select
                className="at-select at-desktop-sort-select"
                value={sortParam}
                onChange={(e) => setFilterParam({ sort: e.target.value })}
                aria-label={zh ? '排序方式' : 'Sort'}
              >
                {SORT_OPTIONS.map((s) => (
                  <option key={s.id} value={s.id}>
                    {zh ? s.labelZh : s.labelEn}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <div className="at-pill-group at-desktop-channel-row">
            <button
              type="button"
              className={`at-chip is-channel ${channelParam === 'ALL' ? 'is-active' : ''}`}
              onClick={() => setFilterParam({ channel: 'ALL' })}
            >
              {zh ? '全渠道' : 'All Channels'}
            </button>
            {WORKSHOP_CHANNEL_FILTER_OPTIONS.map((ch) => (
              <button
                key={ch.id}
                type="button"
                className={`at-chip is-channel ${channelParam === ch.id ? 'is-active' : ''}`}
                onClick={() => setFilterParam({ channel: ch.id })}
              >
                {zh ? ch.labelZh : ch.labelEn}
              </button>
            ))}
            {tagParam && (
              <button
                type="button"
                className="at-chip is-active-tag"
                onClick={() => setFilterParam({ tag: null })}
                title={zh ? '点击取消该标签筛选' : 'Clear tag filter'}
              >
                <span>#{tagParam}</span>
                <span aria-hidden="true">×</span>
              </button>
            )}
          </div>
          {tagParam && (
            <div className="at-mobile-active-tag-bar">
              <button
                type="button"
                className="at-chip is-active-tag"
                onClick={() => setFilterParam({ tag: null })}
                title={zh ? '点击取消该标签筛选' : 'Clear tag filter'}
              >
                <span>#{tagParam}</span>
                <span aria-hidden="true">×</span>
              </button>
            </div>
          )}
        </div>

        {loadError && (
          <div
            className="at-pillar-card"
            style={{ textAlign: 'center', alignItems: 'center', gap: 10, padding: '28px 24px', marginBottom: 20 }}
          >
            <strong style={{ display: 'block', fontSize: 15 }}>{loadError}</strong>
            <button type="button" className="at-btn-rose" onClick={() => void loadMods()}>
              {zh ? '重新加载' : 'Retry'}
            </button>
          </div>
        )}

        {!loadError && loading && pagedMods.length === 0 ? (
          <div className="at-mod-grid" aria-hidden="true">
            {Array.from({ length: 6 }).map((_, i) => (
              <div key={i} className="at-skeleton-card">
                <div className="at-skel-art" />
                <div className="at-skel-line" style={{ width: '70%', height: 18 }} />
                <div className="at-skel-line" style={{ width: '92%', height: 13 }} />
                <div className="at-skel-line" style={{ width: '55%', height: 13 }} />
              </div>
            ))}
          </div>
        ) : !loadError && !loading && pagedMods.length === 0 ? (
          <div className="at-pillar-card" style={{ textAlign: 'center', alignItems: 'center', padding: 40 }}>
            <strong style={{ display: 'block', fontSize: 16, marginBottom: 6 }}>
              {zh ? '未匹配到符合条件的模组' : 'No matching mods found'}
            </strong>
            <span style={{ fontSize: 13, color: 'var(--at-ink-muted)' }}>
              {zh ? '试试清空搜索关键词或切换「全渠道 / 全部格式」查看全部内容。' : 'Try clearing filters.'}
            </span>
          </div>
        ) : !loadError ? (
          <div className={`at-mod-grid ${viewMode === 'list' ? 'is-list' : ''}`}>
            {pagedMods.map((item, idx) => {
              const modUrl = `/mod/${encodeURIComponent(item.slug || item.id)}`;
              const authorKey = item.authorKey || (item.authorUid ? String(item.authorUid) : item.author);
              const authorUrl = `/author/${encodeURIComponent(authorKey)}`;
              const multiBadge = modPlatformSummaryBadge(item, zh);
              const channels = sanitizeWorkshopPlatforms(item.platforms);
              const hasMobile = channels.some((c) => ['ANDROID_CN', 'PE', 'MOBILE'].includes(c));
              const hasPc = channels.length === 0 || channels.some((c) => !['ANDROID_CN', 'PE', 'MOBILE'].includes(c));
              const platLabel = hasPc && hasMobile ? 'PC · PE' : hasMobile ? (zh ? '安卓 PE' : 'Android PE') : (zh ? 'PC 专享' : 'PC Only');
              const dateLabel = formatDateLabel(item as ModWithDates, zh);
              const isXspkg = item.installKind === 'xspkg';
              const isNativeConfig = item.installKind === 'native_config';
              const isOfficialMod = isXspkg || isNativeConfig || item.id.startsWith('xingshu.launcher.');

              return (
                <article
                  key={item.id}
                  className="at-mod-card"
                  style={{ animationDelay: `${Math.min(idx, 11) * 26}ms` }}
                  data-cursor="card"
                >
                  <div className="at-mod-card-top">
                    <div
                      className="at-card-cover-wrap"
                      onClick={() => navigate(modUrl)}
                    >
                      {renderArtworkStage(item, 'is-card')}
                      <span className={`at-mobile-thumb-pill ${isOfficialMod ? 'is-official' : hasPc && hasMobile ? 'is-dual' : ''}`}>
                        {isOfficialMod ? (zh ? '官方' : 'Official') : hasPc && hasMobile ? (zh ? '双端' : 'Dual') : item.categoryLabel}
                      </span>
                      <div className="at-cover-badges">
                        <span className={`at-badge ${isOfficialMod ? 'is-official' : 'is-bundle'}`}>
                          {isOfficialMod ? (zh ? '官方模块' : 'Official') : (item.categoryLabel || installKindLabel(item.installKind))}
                        </span>
                        <span className="at-badge is-verified atelier-tnum">
                          <Check size={11} strokeWidth={2.6} />
                          <span>
                            {isNativeConfig
                              ? zh ? '免框架原生' : 'No Core'
                              : isXspkg
                                ? zh ? 'SHA-256 核验' : 'SHA-256'
                                : item.version ? `v${item.version}` : 'Verified'}
                          </span>
                        </span>
                      </div>
                      <div className="at-cover-bottom-bar">
                        <span className={`at-badge is-plat ${!hasPc && hasMobile ? 'is-plat-pe' : ''}`}>
                          {platLabel}
                        </span>
                        {multiBadge && <span className="at-badge is-multi atelier-tnum">{multiBadge}</span>}
                      </div>
                    </div>

                    <div className="at-mod-body">
                      <Link to={modUrl} className="at-mod-title" title={item.name}>
                        {item.name}
                      </Link>

                      <div className="at-mod-author-row">
                        <Link
                          to={authorUrl}
                          className="at-author-link"
                          onClick={(e) => e.stopPropagation()}
                        >
                          <PlatformUserAvatar
                            name={item.author}
                            avatarUrl={item.authorAvatarUrl}
                            avatarColor={item.authorAvatarColor}
                            size={18}
                            fontSize={10}
                          />
                          <span>{item.author}</span>
                        </Link>
                        {dateLabel && <span className="atelier-tnum at-mod-date">{dateLabel}</span>}
                      </div>

                      <p
                        className="at-mod-desc"
                        style={{ cursor: 'pointer' }}
                        onClick={() => navigate(modUrl)}
                        title={item.description}
                      >
                        {item.description}
                      </p>

                      <div className="at-mod-tags">
                        <button
                          type="button"
                          className="at-tag is-clickable"
                          onClick={(e) => {
                            e.stopPropagation();
                            setFilterParam({ category: item.category, tag: null });
                          }}
                          title={zh ? `筛选分类：${item.categoryLabel}` : `Filter by ${item.categoryLabel}`}
                        >
                          {item.categoryLabel}
                        </button>
                        <span className="at-tag">{zh ? 'PC 四服' : 'PC'}</span>
                        {hasMobile && (
                          <button
                            type="button"
                            className="at-tag pe is-clickable"
                            onClick={(e) => {
                              e.stopPropagation();
                              setFilterParam({ channel: 'ANDROID_CN' });
                            }}
                            title={zh ? '筛选支持安卓 / PE 的模组' : 'Filter Android / PE mods'}
                          >
                            {formatWorkshopChannelName('ANDROID_CN', zh)}
                          </button>
                        )}
                        {(item.tags || [])
                          .filter((t) => t && t !== item.categoryLabel)
                          .slice(0, 2)
                          .map((t) => (
                            <button
                              key={t}
                              type="button"
                              className="at-tag is-clickable"
                              onClick={(e) => {
                                e.stopPropagation();
                                setFilterParam({ tag: t });
                              }}
                              title={zh ? `按标签「${t}」筛选` : `Filter by tag ${t}`}
                            >
                              {t}
                            </button>
                          ))}
                      </div>
                    </div>
                  </div>

                  {/* Directly clickable Lobby EmoteReactionBar (full parity with classic browse cards) */}
                  <div className="at-card-emotes" onClick={(e) => e.stopPropagation()}>
                    <EmoteReactionBar
                      modId={item.id}
                      reactions={item.reactions}
                      reactionTotal={item.reactionTotal}
                      viewerEmoteId={item.viewerState?.viewerEmoteId}
                      viewerEmoteIds={item.viewerState?.viewerEmoteIds}
                      mode="card"
                      onUpdated={(next) => handleReactionUpdated(item.id, next)}
                    />

                    <div className="at-mod-stats-line">
                      <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
                        <span className="atelier-tnum">
                          {item.downloads ?? 0} {zh ? '下载' : 'DLs'}
                          <span className="at-mod-size-inline">
                            {item.sizeBytes > 0
                              ? ` · ${formatModBytes(item.sizeBytes)}`
                              : isNativeConfig
                                ? zh ? ' · 免框架原生' : ' · Native'
                                : ''}
                          </span>
                        </span>
                      </div>
                      <Link to={modUrl} className="at-mod-action-btn">
                        <span>{zh ? '查看详情' : 'Details'}</span>
                        <Download size={13} className="at-mod-action-ico" />
                      </Link>
                    </div>
                  </div>
                </article>
              );
            })}
          </div>
        ) : null}

        {filteredMods.length > 0 && (
          <div className="at-pagination">
            <div style={{ display: 'flex', alignItems: 'center', gap: 8, fontSize: 12.5, color: 'var(--at-ink-secondary)' }}>
              <span>{zh ? '每页显示' : 'Per page'}</span>
              <select
                className="at-select"
                value={pageSize}
                onChange={(e) => {
                  setPageSize(Number(e.target.value));
                  setPage(1);
                }}
              >
                {PAGE_SIZE_OPTIONS.map((sz) => (
                  <option key={sz} value={sz}>
                    {sz}
                  </option>
                ))}
              </select>
              <span className="atelier-tnum">
                {zh ? `第 ${safePage} / ${totalPages} 页 · 共 ${filteredMods.length} 项` : `Page ${safePage}/${totalPages}`}
              </span>
            </div>

            <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
              <button
                type="button"
                className="at-icon-pill"
                disabled={safePage <= 1}
                onClick={() => setPage((p) => Math.max(1, p - 1))}
              >
                <ChevronLeft size={14} />
                <span>{zh ? '上一页' : 'Prev'}</span>
              </button>
              <button
                type="button"
                className="at-icon-pill"
                disabled={safePage >= totalPages}
                onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
              >
                <span>{zh ? '下一页' : 'Next'}</span>
                <ChevronRight size={14} />
              </button>
            </div>
          </div>
        )}
      </section>
    </div>
  );
};
