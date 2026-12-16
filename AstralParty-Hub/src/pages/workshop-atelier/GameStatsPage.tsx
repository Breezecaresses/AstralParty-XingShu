import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  Activity,
  ArrowDown,
  ArrowUp,
  ArrowUpDown,
  BarChart3,
  Check,
  ChevronDown,
  Cpu,
  Database,
  Flame,
  ImageDown,
  Layers,
  MapPin,
  RefreshCw,
  Search,
  ShieldAlert,
  Sparkles,
  Swords,
  Trophy,
  Users,
  X,
} from 'lucide-react';
import { Link, useSearchParams } from 'react-router-dom';
import { isPlatformAdmin, usePlatformAccount } from '../../shared/platformAccountClient';
import { assetUrl, webApiBaseUrl } from '../../shared/runtime';
import { useAtelierContext } from './AtelierWorkshopLayout';
import { exportHeroRankingPosterPng } from './exportHeroRankingImage';
import './game-stats.css';

/* ── API Response Types ─────────────────────────────────────────────────── */

interface HeroSlotStat {
  slot: number;
  label: string;
  picks: number;
  wins: number;
  winRate: number | null;
  share: number;
}

interface HeroChipUsage {
  chipId: number;
  name: string;
  quality: string;
  tag: string;
  desc: string;
  count: number;
  pickRate: number;
}

interface HeroCareerInfo {
  fightCount: number;
  shareRate: number;
  owners: number;
  ownedRate: number;
  breakthroughCount: number;
  breakthroughRate: number;
  avgPveLevel: number | null;
}

interface HeroStatRow {
  heroId: number;
  name: string;
  slang: string;
  aliases: string[];
  matches: number;
  picks: number;
  pickRate: number;
  matchPresenceRate: number;
  wins: number;
  winRate: number | null;
  giveUpCount: number;
  giveUpRate: number | null;
  avgGold: number | null;
  avgLevel: number | null;
  avgPlayerLevel: number | null;
  deepSamples: number;
  avgTurns: number | null;
  avgDeaths: number | null;
  avgDamage: number | null;
  avgTaken: number | null;
  avgHealing: number | null;
  avgKills: number | null;
  avgTransfer: number | null;
  avgMovement: number | null;
  avgMaxHit: number | null;
  avgDiceSix: number | null;
  liveSamples: number;
  avgAttack: number | null;
  avgDefense: number | null;
  avgMaxHp: number | null;
  avgLiveRound: number | null;
  slotStats: HeroSlotStat[];
  topChips: HeroChipUsage[];
  career: HeroCareerInfo;
}

interface MapHeroBrief {
  heroId: number;
  name: string;
  slang: string;
  count: number;
}

interface MapStatRow {
  arenaId: number;
  name: string;
  matchCount: number;
  roomCount: number;
  totalCount: number;
  shareRate: number;
  avgRound: number | null;
  winRate: number | null;
  difficulties: Array<{ difficulty: number; label: string; count: number }>;
  topHeroes: MapHeroBrief[];
}

interface ChipStatRow {
  chipId: number;
  name: string;
  quality: string;
  tag: string;
  desc: string;
  count: number;
  pickRate: number;
  topHeroes: MapHeroBrief[];
}

interface SynergyRow {
  heroA: number;
  nameA: string;
  slangA: string;
  heroB: number;
  nameB: string;
  slangB: string;
  matches: number;
  wins: number;
  winRate: number;
  pickRate: number;
}

interface DailyTrendPoint {
  date: string;
  matches: number;
  picks: number;
  winRate: number;
  giveUpRate: number;
}

interface StatsOverview {
  uniqueMatches: number;
  totalRawRecords: number;
  totalPicks: number;
  deepSampleMatches: number;
  deepSamplePicks: number;
  liveRoomsCount: number;
  livePlayerSnapshots: number;
  chipSamplePlayers: number;
  overallWinRate: number;
  overallGiveUpRate: number;
  avgTurns: number | null;
  avgDeaths: number | null;
  avgDamage: number | null;
  avgTransfer: number | null;
  avgAttack: number | null;
  syncedAccountsCount: number;
  publicPlayersCount: number;
  uniqueTrackedUids: number;
  totalCareerFights: number;
  earliestMatchAt: number | null;
  latestMatchAt: number | null;
  modeBreakdown: { coop: number; pvp: number; other: number };
  slotTotals: Array<{ slot: number; label: string; picks: number; wins: number; winRate: number | null }>;
  recommendedMinMatches: number;
}

interface MatchStatsPayload {
  generatedAt: string;
  cacheTtlSeconds: number;
  filters: { slot: string; mode: string; days: number; arenaId: number };
  overview: StatsOverview;
  heroes: HeroStatRow[];
  maps: MapStatRow[];
  chips: ChipStatRow[];
  synergies: SynergyRow[];
  dailyTrend: DailyTrendPoint[];
}

type SlotKey = 'all' | 'back' | 'front' | '0' | '1' | '2' | '3';
type ModeKey = 'all' | 'coop' | 'pvp';
type ViewTab = 'heroes' | 'slots' | 'meta' | 'synergy';
type SortKey =
  | 'winRate'
  | 'pickRate'
  | 'matches'
  | 'picks'
  | 'avgTurns'
  | 'avgDeaths'
  | 'avgDamage'
  | 'avgTransfer'
  | 'avgAttack'
  | 'giveUpRate'
  | 'careerFights';

const SLOT_OPTIONS: Array<{ key: SlotKey; label: string; heading: string }> = [
  { key: 'all', label: '全部号位', heading: '全号位 (1·2·3·4 号位) 角色排行' },
  { key: 'back', label: '后置位 (3·4)', heading: '后置位 (3·4 号位) 角色排行' },
  { key: 'front', label: '前置位 (1·2)', heading: '前置位 (1·2 号位) 角色排行' },
  { key: '0', label: '1号位', heading: '1 号位角色排行' },
  { key: '1', label: '2号位', heading: '2 号位角色排行' },
  { key: '2', label: '3号位', heading: '3 号位角色排行' },
  { key: '3', label: '4号位', heading: '4 号位角色排行' },
];

const SORT_LABELS: Record<SortKey, string> = {
  winRate: '胜率',
  pickRate: '出场率',
  matches: '场数',
  picks: '人次',
  avgTurns: '平均轮次',
  avgDeaths: '平均倒地',
  avgDamage: '平均伤害',
  avgTransfer: '平均转账',
  avgAttack: '平均攻击',
  giveUpRate: '拔线率',
  careerFights: '生涯总场',
};

// Curated editorial palette for hero pick-rate bars (distinct, calm, printable)
const HERO_BAR_COLORS = [
  '#2563eb',
  '#be185d',
  '#059669',
  '#d97706',
  '#7c3aed',
  '#0891b2',
  '#dc2626',
  '#4f46e5',
  '#0d9488',
  '#c026d3',
  '#ea580c',
  '#0284c7',
];

function heroBarColor(heroId: number): string {
  return HERO_BAR_COLORS[heroId % HERO_BAR_COLORS.length];
}

function heroAvatarUrl(heroId: number): string {
  if (heroId >= 101 && heroId <= 130) {
    return assetUrl(`catalog/UT_AccountHeadShot_709${String(heroId - 100).padStart(2, '0')}.webp`);
  }
  if (heroId >= 301 && heroId <= 399) {
    return assetUrl(`catalog/UT_AccountHeadShot_709${heroId}.webp`);
  }
  return assetUrl('brand/xingshu.svg');
}

function fmtInt(n: number | null | undefined): string {
  if (n === null || n === undefined || Number.isNaN(n)) return '—';
  return Math.round(n).toLocaleString('zh-CN');
}

function fmtNum(n: number | null | undefined, digits = 1): string {
  if (n === null || n === undefined || Number.isNaN(n)) return '—';
  return n.toFixed(digits);
}

function fmtPct(n: number | null | undefined, digits = 1): string {
  if (n === null || n === undefined || Number.isNaN(n)) return '—';
  return `${n.toFixed(digits)}%`;
}

function fmtDateShort(ts: number | null | undefined): string {
  if (!ts) return '—';
  const d = new Date(ts * 1000);
  const y = d.getFullYear();
  const m = String(d.getMonth() + 1).padStart(2, '0');
  const day = String(d.getDate()).padStart(2, '0');
  return `${y}-${m}-${day}`;
}

function qualityClass(q: string): string {
  if (q === '金') return 'is-gold';
  if (q === '紫') return 'is-purple';
  return 'is-blue';
}

function chipTagLabel(tag: string): string {
  const map: Record<string, string> = {
    Attack: '攻击',
    Tank: '生存',
    Card: '卡牌',
    Support: '辅助',
    Generic: '通用',
  };
  return map[tag] || tag || '通用';
}

const statsCache = new Map<string, MatchStatsPayload>();

/** 选中某张地图时，结算收录少于这个数就提示「样本较少」 */
const SMALL_MAP_SAMPLE = 100;

const statsKey = (slot: SlotKey, mode: ModeKey, days: number, arenaId: number) =>
  `${slot}:${mode}:${days}:${arenaId}`;

async function requestStats(
  slot: SlotKey,
  mode: ModeKey,
  days: number,
  arenaId: number,
  forceRefresh = false,
): Promise<MatchStatsPayload> {
  const qs = new URLSearchParams({ slot, mode, days: String(days) });
  // 服务端支持按地图（arenaId）筛选；只统计带地图信息的对局（已解析回放的深度样本）
  if (arenaId) qs.set('arenaId', String(arenaId));
  const res = await fetch(`${webApiBaseUrl()}/api/stats/matches?${qs.toString()}`, {
    cache: forceRefresh ? 'no-cache' : 'default',
  });
  if (!res.ok) {
    throw new Error(`HTTP ${res.status}`);
  }
  const payload = (await res.json()) as MatchStatsPayload;
  statsCache.set(statsKey(slot, mode, days, arenaId), payload);
  return payload;
}

export const GameStatsPage: React.FC = () => {
  const [searchParams, setSearchParams] = useSearchParams();
  const { user } = usePlatformAccount();
  const { theme } = useAtelierContext();
  const isAdmin = isPlatformAdmin(user);

  const initialSlot = ((): SlotKey => {
    const raw = (searchParams.get('slot') || 'all').toLowerCase();
    return SLOT_OPTIONS.some((o) => o.key === raw) ? (raw as SlotKey) : 'all';
  })();
  const initialMode = ((): ModeKey => {
    const raw = (searchParams.get('mode') || 'all').toLowerCase();
    return raw === 'coop' || raw === 'pvp' ? raw : 'all';
  })();
  const initialDays = ((): number => {
    const n = Number(searchParams.get('days') || '0');
    return n === 7 || n === 30 || n === 90 ? n : 0;
  })();
  const initialArena = ((): number => {
    const n = Number(searchParams.get('map') || '0');
    return Number.isInteger(n) && n > 0 ? n : 0;
  })();
  const initialTab = ((): ViewTab => {
    const raw = (searchParams.get('tab') || 'heroes').toLowerCase();
    return raw === 'slots' || raw === 'meta' || raw === 'synergy' ? raw : 'heroes';
  })();

  const [slot, setSlot] = useState<SlotKey>(initialSlot);
  const [mode, setMode] = useState<ModeKey>(initialMode);
  const [days, setDays] = useState<number>(initialDays);
  const [arenaId, setArenaId] = useState<number>(initialArena);
  const [viewTab, setViewTab] = useState<ViewTab>(initialTab);
  const [minFilterMode, setMinFilterMode] = useState<'recommended' | 'all' | '100'>('all');
  const [query, setQuery] = useState('');
  const [sortKey, setSortKey] = useState<SortKey>('winRate');
  const [sortDir, setSortDir] = useState<'desc' | 'asc'>('desc');
  const [expandedHeroId, setExpandedHeroId] = useState<number | null>(null);

  // Meta sub-filters
  const [chipQualityFilter, setChipQualityFilter] = useState<string>('all');
  const [chipTagFilter, setChipTagFilter] = useState<string>('all');
  const [synSort, setSynSort] = useState<'matches' | 'winRate'>('matches');
  const [activeTrendIdx, setActiveTrendIdx] = useState<number | null>(null);

  const cacheKey = statsKey(slot, mode, days, arenaId);
  // 地图下拉框的选项来自「不筛地图」的那份数据（筛了地图后，返回的地图列表只剩一张）
  const baseKey = statsKey(slot, mode, days, 0);
  const [mapOptions, setMapOptions] = useState<{ key: string; maps: MapStatRow[] } | null>(() => {
    const base = statsCache.get(baseKey);
    return base ? { key: baseKey, maps: base.maps } : null;
  });
  const [data, setData] = useState<MatchStatsPayload | null>(() => statsCache.get(cacheKey) || null);
  const [loading, setLoading] = useState<boolean>(() => !statsCache.has(cacheKey));
  const [refreshing, setRefreshing] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);
  const [exportingImage, setExportingImage] = useState<boolean>(false);
  const [exportNotice, setExportNotice] = useState<string | null>(null);

  // Sync URL query params quietly
  useEffect(() => {
    const next = new URLSearchParams();
    if (slot !== 'all') next.set('slot', slot);
    if (mode !== 'all') next.set('mode', mode);
    if (days !== 0) next.set('days', String(days));
    if (arenaId !== 0) next.set('map', String(arenaId));
    if (viewTab !== 'heroes') next.set('tab', viewTab);
    setSearchParams(next, { replace: true });
  }, [slot, mode, days, arenaId, viewTab, setSearchParams]);

  // 最近一次请求的筛选条件；快速切换筛选时，只采用最后一次请求的结果
  const latestStatsKey = useRef(cacheKey);

  const fetchStats = useCallback(
    async (forceRefresh = false) => {
      const key = statsKey(slot, mode, days, arenaId);
      latestStatsKey.current = key;
      const cached = !forceRefresh ? statsCache.get(key) : undefined;
      if (cached) {
        setData(cached);
        if (arenaId === 0) setMapOptions({ key, maps: cached.maps });
        setLoading(false);
        setError(null);
      } else if (!data) {
        setLoading(true);
      } else {
        setRefreshing(true);
      }

      try {
        const payload = await requestStats(slot, mode, days, arenaId, forceRefresh);
        // 已经切到别的筛选了：结果仍会进缓存，但不再显示
        if (latestStatsKey.current !== key) return;
        setData(payload);
        if (arenaId === 0) {
          setMapOptions({ key, maps: payload.maps });
        } else if (forceRefresh) {
          const curBaseKey = statsKey(slot, mode, days, 0);
          void requestStats(slot, mode, days, 0, true)
            .then((basePayload) => {
              if (latestStatsKey.current === key) {
                setMapOptions({ key: curBaseKey, maps: basePayload.maps });
              }
            })
            .catch(() => {});
        }
        setError(null);
      } catch (err) {
        if (latestStatsKey.current !== key) return;
        setError(err instanceof Error ? err.message : '数据加载失败，请稍后重试');
      } finally {
        if (latestStatsKey.current === key) {
          setLoading(false);
          setRefreshing(false);
        }
      }
    },
    [slot, mode, days, arenaId],
  );

  useEffect(() => {
    void fetchStats(false);
  }, [fetchStats]);

  // 已选地图时，另外取一份「不筛地图」的数据，用来填地图下拉框
  useEffect(() => {
    if (arenaId === 0 || mapOptions?.key === baseKey) return;
    const cached = statsCache.get(baseKey);
    if (cached) {
      setMapOptions({ key: baseKey, maps: cached.maps });
      return;
    }
    let cancelled = false;
    requestStats(slot, mode, days, 0)
      .then((payload) => {
        if (!cancelled) setMapOptions({ key: baseKey, maps: payload.maps });
      })
      .catch(() => {
        // 下拉框拿不到选项时只影响切换地图，主数据的错误由 fetchStats 负责展示
      });
    return () => {
      cancelled = true;
    };
  }, [arenaId, baseKey, mapOptions?.key, slot, mode, days]);

  // 有结算收录的地图才能筛选，按场次从多到少排
  const selectableMaps = useMemo(
    () =>
      mapOptions?.key === baseKey
        ? mapOptions.maps.filter((m) => m.matchCount > 0).sort((a, b) => b.matchCount - a.matchCount)
        : [],
    [mapOptions, baseKey],
  );
  const selectedMap = selectableMaps.find((m) => m.arenaId === arenaId) ?? null;

  // 换了模式或时间后，原来选的地图在新范围里没有对局，就退回「全部地图」
  useEffect(() => {
    if (arenaId !== 0 && mapOptions?.key === baseKey && !selectedMap) setArenaId(0);
  }, [arenaId, mapOptions?.key, baseKey, selectedMap]);

  const effectiveMinMatches = useMemo(() => {
    if (!data) return 0;
    if (minFilterMode === 'all') return 0;
    if (minFilterMode === '100') return 100;
    return data.overview.recommendedMinMatches;
  }, [data, minFilterMode]);

  const handleSort = (key: SortKey) => {
    if (sortKey === key) {
      setSortDir((prev) => (prev === 'desc' ? 'asc' : 'desc'));
    } else {
      setSortKey(key);
      // Lower is better for turns, deaths & giveUpRate -> default asc on first click
      setSortDir(key === 'avgTurns' || key === 'avgDeaths' || key === 'giveUpRate' ? 'asc' : 'desc');
    }
  };

  const sortHeroes = useCallback(
    (list: HeroStatRow[]) => {
      const getVal = (h: HeroStatRow): number | null => {
        switch (sortKey) {
          case 'winRate':
            return h.winRate;
          case 'pickRate':
            return h.pickRate;
          case 'matches':
            return h.matches;
          case 'picks':
            return h.picks;
          case 'avgTurns':
            return h.avgTurns;
          case 'avgDeaths':
            return h.avgDeaths;
          case 'avgDamage':
            return h.avgDamage;
          case 'avgTransfer':
            return h.avgTransfer;
          case 'avgAttack':
            return h.avgAttack;
          case 'giveUpRate':
            return h.giveUpRate;
          case 'careerFights':
            return h.career.fightCount;
        }
      };

      return [...list].sort((a, b) => {
        const va = getVal(a);
        const vb = getVal(b);
        if (va === null && vb === null) return b.picks - a.picks;
        if (va === null) return 1;
        if (vb === null) return -1;
        if (va === vb) return b.picks - a.picks;
        return sortDir === 'desc' ? vb - va : va - vb;
      });
    },
    [sortKey, sortDir],
  );

  const allSortedHeroes = useMemo(() => {
    if (!data) return [];
    return sortHeroes(data.heroes);
  }, [data, sortHeroes]);

  const filteredHeroes = useMemo(() => {
    if (!data) return [];
    const q = query.trim().toLowerCase();
    const list = data.heroes.filter((h) => {
      if (h.picks < effectiveMinMatches) return false;
      if (!q) return true;
      if (h.name.toLowerCase().includes(q) || h.slang.toLowerCase().includes(q)) return true;
      return h.aliases.some((a) => a.toLowerCase().includes(q));
    });
    return sortHeroes(list);
  }, [data, effectiveMinMatches, query, sortHeroes]);

  const maxPickRate = useMemo(() => {
    if (!filteredHeroes.length) return 10;
    return Math.max(1, ...filteredHeroes.map((h) => h.pickRate));
  }, [filteredHeroes]);

  const filteredChips = useMemo(() => {
    if (!data) return [];
    return data.chips.filter((c) => {
      if (chipQualityFilter !== 'all' && c.quality !== chipQualityFilter) return false;
      if (chipTagFilter !== 'all' && c.tag !== chipTagFilter) return false;
      return true;
    });
  }, [data, chipQualityFilter, chipTagFilter]);

  const sortedSynergies = useMemo(() => {
    if (!data) return [];
    return [...data.synergies].sort((a, b) =>
      synSort === 'winRate'
        ? b.winRate - a.winRate || b.matches - a.matches
        : b.matches - a.matches || b.winRate - a.winRate,
    );
  }, [data, synSort]);

  const slotMeta = SLOT_OPTIONS.find((o) => o.key === slot) || SLOT_OPTIONS[0];
  const ov = data?.overview;

  const handleExportAllHeroesImage = useCallback(async () => {
    if (!isAdmin || !data || exportingImage) return;
    setExportingImage(true);
    setExportNotice(null);
    try {
      const baseModeLabel = mode === 'coop' ? '合作挑战' : mode === 'pvp' ? '标准 PVP' : '全部模式';
      const modeLabel = arenaId !== 0 ? `${baseModeLabel} · ${selectedMap?.name ?? `地图 #${arenaId}`}` : baseModeLabel;
      const daysLabel = days === 0 ? '全部时期' : `近 ${days} 天`;
      const dateSpan =
        data.overview.earliestMatchAt && data.overview.latestMatchAt
          ? `${fmtDateShort(data.overview.earliestMatchAt)} ~ ${fmtDateShort(data.overview.latestMatchAt)}`
          : '';
      await exportHeroRankingPosterPng({
        title: slotMeta.heading,
        slotLabel: slotMeta.label,
        modeLabel,
        daysLabel,
        sortLabel: SORT_LABELS[sortKey],
        sortDirLabel: sortDir === 'asc' ? '升序' : '降序',
        dateSpan,
        theme,
        overview: data.overview,
        heroes: allSortedHeroes.map((h) => ({
          heroId: h.heroId,
          name: h.name,
          slang: h.slang,
          matches: h.matches,
          picks: h.picks,
          pickRate: h.pickRate,
          winRate: h.winRate,
          giveUpRate: h.giveUpRate,
          avgTurns: h.avgTurns,
          avgDeaths: h.avgDeaths,
          avgDamage: h.avgDamage,
          avgTransfer: h.avgTransfer,
          avgAttack: h.avgAttack,
          careerFights: h.career.fightCount,
          avatarUrl: heroAvatarUrl(h.heroId),
          barColor: heroBarColor(h.heroId),
        })),
      });
      setExportNotice(`已导出 ${allSortedHeroes.length} 名角色 PNG`);
      window.setTimeout(() => setExportNotice(null), 2600);
    } catch (err) {
      setError(err instanceof Error ? `导出排行图失败：${err.message}` : '导出排行图失败，请重试');
    } finally {
      setExportingImage(false);
    }
  }, [isAdmin, data, exportingImage, mode, days, arenaId, selectedMap, slotMeta, sortKey, sortDir, theme, allSortedHeroes]);

  const renderSortIcon = (key: SortKey) => {
    if (sortKey !== key) return <ArrowUpDown size={11} style={{ opacity: 0.4 }} />;
    return sortDir === 'desc' ? <ArrowDown size={11} /> : <ArrowUp size={11} />;
  };

  const winRateTone = (wr: number | null): string => {
    if (wr === null || !ov) return '';
    const diff = wr - ov.overallWinRate;
    if (diff >= 1.2) return 'is-good';
    if (diff <= -1.8) return 'is-bad';
    if (diff <= -0.8) return 'is-warn';
    return '';
  };

  const turnsTone = (t: number | null): string => {
    if (t === null || !ov || ov.avgTurns === null) return '';
    const diff = t - ov.avgTurns;
    if (diff <= -0.35) return 'is-good';
    if (diff >= 0.35) return 'is-warn';
    return '';
  };

  const deathsTone = (d: number | null): string => {
    if (d === null || !ov || ov.avgDeaths === null) return '';
    const diff = d - ov.avgDeaths;
    if (diff <= -0.1) return 'is-good';
    if (diff >= 0.12) return 'is-warn';
    return '';
  };

  const giveUpTone = (g: number | null): string => {
    if (g === null || !ov) return '';
    if (g >= ov.overallGiveUpRate + 1.5 && g >= 2.5) return 'is-bad';
    if (g <= Math.max(0.5, ov.overallGiveUpRate - 0.8)) return 'is-good';
    return '';
  };

  const activeTrendPoint = useMemo(() => {
    if (!data || !data.dailyTrend.length) return null;
    const idx = activeTrendIdx !== null ? activeTrendIdx : data.dailyTrend.length - 1;
    return data.dailyTrend[Math.min(data.dailyTrend.length - 1, Math.max(0, idx))];
  }, [data, activeTrendIdx]);

  const maxDailyMatches = useMemo(() => {
    if (!data || !data.dailyTrend.length) return 1;
    return Math.max(1, ...data.dailyTrend.map((d) => d.matches));
  }, [data]);

  return (
    <div className="gs-page">
      {/* Editorial Header */}
      <header className="gs-head">
        <div className="gs-head-title-wrap">
          <div className="gs-eyebrow">
            <span className="gs-eyebrow-dot" />
            <span>XINGSHU BOT TELEMETRY · 实时全库对局统计</span>
          </div>
          <h1>《吉星派对》全库角色与对局数据统计</h1>
          <p className="gs-head-desc">
            基于星枢 QQ Bot 全库采集的去重对局记录、深度回放战报、实时观战面板与已同步账号生涯数据实时聚合（已自动剔除人机 AI 与重复录像，零个人隐私暴露）。
          </p>
        </div>

        <div className="gs-head-meta">
          {ov && (
            <span className="gs-meta-chip" title="对局收录时间跨度">
              <Database size={13} />
              <span>
                覆盖 {fmtDateShort(ov.earliestMatchAt)} ~ {fmtDateShort(ov.latestMatchAt)}
              </span>
            </span>
          )}
          {isAdmin && data && (
            <button
              type="button"
              className={`gs-export-btn ${exportNotice ? 'is-done' : ''}`}
              onClick={() => void handleExportAllHeroesImage()}
              disabled={loading || exportingImage || allSortedHeroes.length === 0}
              title={`仅管理员可见 · 按当前号位与排序导出全部 ${allSortedHeroes.length} 名角色高清 PNG 排行长图`}
            >
              {exportingImage ? (
                <RefreshCw size={13} className="gs-spin" />
              ) : exportNotice ? (
                <Check size={13} />
              ) : (
                <ImageDown size={13} />
              )}
              <span>
                {exportingImage
                  ? '生成排行图中…'
                  : exportNotice || `导出全部角色排行图 (${allSortedHeroes.length})`}
              </span>
            </button>
          )}
          <Link to="/stats/me" className="gs-refresh-btn" style={{ textDecoration: 'none' }}>
            <span>我的战绩分析 →</span>
          </Link>
          <button
            type="button"
            className="gs-refresh-btn"
            onClick={() => void fetchStats(true)}
            disabled={loading || refreshing}
          >
            <RefreshCw size={13} className={refreshing || loading ? 'gs-spin' : ''} />
            <span>{refreshing ? '刷新中…' : '刷新统计'}</span>
          </button>
        </div>
      </header>

      {/* 5-Card KPI Telemetry Strip */}
      {ov && (
        <section className="gs-kpi-grid" aria-label="核心统计概览">
          <div className="gs-kpi-card">
            <div className="gs-kpi-label">
              <span>去重收录对局</span>
              <Trophy size={14} />
            </div>
            <div className="gs-kpi-val">{fmtInt(ov.uniqueMatches)}</div>
            <div className="gs-kpi-sub">
              原始 {fmtInt(ov.totalRawRecords)} 条 · 深度结算 {fmtInt(ov.deepSampleMatches)} 场
            </div>
          </div>

          <div className="gs-kpi-card">
            <div className="gs-kpi-label">
              <span>当前筛选出场人次</span>
              <Users size={14} />
            </div>
            <div className="gs-kpi-val">{fmtInt(ov.totalPicks)}</div>
            <div className="gs-kpi-sub">
              覆盖 {fmtInt(ov.uniqueTrackedUids)} 位独立玩家 · 已剔除 AI
            </div>
          </div>

          <div className="gs-kpi-card">
            <div className="gs-kpi-label">
              <span>全库生涯总场次</span>
              <Flame size={14} />
            </div>
            <div className="gs-kpi-val">{fmtInt(ov.totalCareerFights)}</div>
            <div className="gs-kpi-sub">
              来自 {fmtInt(ov.syncedAccountsCount)} 同步号 + {fmtInt(Math.max(0, ov.uniqueTrackedUids - ov.syncedAccountsCount))} 已录玩家
            </div>
          </div>

          <div className="gs-kpi-card">
            <div className="gs-kpi-label">
              <span>综合胜率 / 通关率</span>
              <BarChart3 size={14} />
            </div>
            <div className="gs-kpi-val is-good">{fmtPct(ov.overallWinRate, 1)}</div>
            <div className="gs-kpi-sub">
              拔线率 {fmtPct(ov.overallGiveUpRate, 2)} · 均轮 {fmtNum(ov.avgTurns, 2)}
            </div>
          </div>

          <div className="gs-kpi-card">
            <div className="gs-kpi-label">
              <span>实时局观测样本</span>
              <Activity size={14} />
            </div>
            <div className="gs-kpi-val">{fmtInt(ov.liveRoomsCount)}</div>
            <div className="gs-kpi-sub">
              {fmtInt(ov.livePlayerSnapshots)} 人次面板 · 均攻 {fmtNum(ov.avgAttack, 2)}
            </div>
          </div>
        </section>
      )}

      {/* Filter & Scope Bar */}
      <section className="gs-controls" aria-label="统计筛选栏">
        <div className="gs-control-row">
          <div className="gs-seg-group" role="tablist" aria-label="号位筛选">
            {SLOT_OPTIONS.map((opt) => {
              let countHint = '';
              if (ov) {
                if (opt.key === 'front') {
                  countHint = fmtInt((ov.slotTotals[0]?.picks || 0) + (ov.slotTotals[1]?.picks || 0));
                } else if (opt.key === 'back') {
                  countHint = fmtInt((ov.slotTotals[2]?.picks || 0) + (ov.slotTotals[3]?.picks || 0));
                } else if (opt.key === '0' || opt.key === '1' || opt.key === '2' || opt.key === '3') {
                  countHint = fmtInt(ov.slotTotals[Number(opt.key)]?.picks || 0);
                }
              }
              return (
                <button
                  key={opt.key}
                  type="button"
                  role="tab"
                  aria-selected={slot === opt.key}
                  className={`gs-seg-btn ${slot === opt.key ? 'is-active' : ''}`}
                  onClick={() => setSlot(opt.key)}
                >
                  <span>{opt.label}</span>
                  {countHint && <span className="gs-seg-count">{countHint}</span>}
                </button>
              );
            })}
          </div>

          <div className="gs-filter-right">
            <select
              className="gs-select"
              aria-label="对局模式"
              value={mode}
              onChange={(e) => setMode(e.target.value as ModeKey)}
            >
              <option value="all">
                全部模式{ov ? ` (${fmtInt(ov.modeBreakdown.coop + ov.modeBreakdown.pvp + ov.modeBreakdown.other)})` : ''}
              </option>
              <option value="coop">
                合作挑战{ov ? ` (${fmtInt(ov.modeBreakdown.coop)})` : ''}
              </option>
              <option value="pvp">
                标准 PVP{ov ? ` (${fmtInt(ov.modeBreakdown.pvp)})` : ''}
              </option>
            </select>

            <select
              className="gs-select"
              aria-label="统计时间窗口"
              value={days}
              onChange={(e) => setDays(Number(e.target.value))}
            >
              <option value={0}>全部时期</option>
              <option value={90}>近 90 天</option>
              <option value={30}>近 30 天</option>
              <option value={7}>近 7 天</option>
            </select>

            <select
              className="gs-select"
              aria-label="地图筛选"
              value={arenaId}
              onChange={(e) => setArenaId(Number(e.target.value))}
              disabled={selectableMaps.length === 0 && arenaId === 0}
            >
              <option value={0}>全部地图</option>
              {arenaId !== 0 && !selectedMap && <option value={arenaId}>地图 #{arenaId}</option>}
              {selectableMaps.map((m) => (
                <option key={m.arenaId} value={m.arenaId}>
                  {m.name} ({fmtInt(m.matchCount)})
                </option>
              ))}
            </select>

            <select
              className="gs-select"
              aria-label="最小出场门槛"
              value={minFilterMode}
              onChange={(e) => setMinFilterMode(e.target.value as 'recommended' | 'all' | '100')}
            >
              <option value="all">显示全部角色 (含新角色)</option>
              <option value="recommended">
                推荐门槛 (≥ {ov?.recommendedMinMatches ?? 10} 人次)
              </option>
              <option value="100">仅高样本 (≥ 100 人次)</option>
            </select>

            <div className="gs-search-box">
              <Search size={14} className="gs-search-ico" />
              <input
                type="text"
                className="gs-search-input"
                placeholder="搜角色名或黑话（如 哈基米 / 太刀）"
                value={query}
                onChange={(e) => setQuery(e.target.value)}
              />
              {query && (
                <button
                  type="button"
                  className="gs-search-clear"
                  onClick={() => setQuery('')}
                  aria-label="清空搜索"
                >
                  <X size={13} />
                </button>
              )}
            </div>
          </div>
        </div>

        {arenaId !== 0 && (
          <div className="gs-map-scope" role="status">
            <MapPin size={14} />
            <span>
              当前只统计「{selectedMap?.name ?? `地图 #${arenaId}`}」
              {ov && <>：{fmtInt(ov.uniqueMatches)} 局</>}。只有已解析回放的对局才知道地图，所以这里的数据只来自这部分对局。
              {ov && ov.uniqueMatches < SMALL_MAP_SAMPLE && (
                <strong className="gs-map-scope-warn"> 样本较少，结果仅供参考。</strong>
              )}
            </span>
            <button type="button" className="gs-map-scope-clear" onClick={() => setArenaId(0)}>
              查看全部地图
            </button>
          </div>
        )}
      </section>

      {/* Primary View Tabs */}
      <nav className="gs-view-tabs" aria-label="分析维度切换">
        <div className="gs-view-tab-list">
          <button
            type="button"
            className={`gs-view-tab ${viewTab === 'heroes' ? 'is-active' : ''}`}
            onClick={() => setViewTab('heroes')}
          >
            <Trophy size={14} />
            <span>角色深度排行</span>
          </button>
          <button
            type="button"
            className={`gs-view-tab ${viewTab === 'slots' ? 'is-active' : ''}`}
            onClick={() => setViewTab('slots')}
          >
            <Layers size={14} />
            <span>号位对比矩阵</span>
          </button>
          <button
            type="button"
            className={`gs-view-tab ${viewTab === 'meta' ? 'is-active' : ''}`}
            onClick={() => setViewTab('meta')}
          >
            <MapPin size={14} />
            <span>地图与热门筹码</span>
          </button>
          <button
            type="button"
            className={`gs-view-tab ${viewTab === 'synergy' ? 'is-active' : ''}`}
            onClick={() => setViewTab('synergy')}
          >
            <Sparkles size={14} />
            <span>组合搭配与趋势</span>
          </button>
        </div>

        {ov && (
          <div className="gs-panel-badge">
            基准均值：胜率 {fmtPct(ov.overallWinRate)} · 轮次 {fmtNum(ov.avgTurns, 2)} · 倒地{' '}
            {fmtNum(ov.avgDeaths, 2)} · 伤害 {fmtNum(ov.avgDamage, 1)} · 攻击 {fmtNum(ov.avgAttack, 2)}
          </div>
        )}
      </nav>

      {/* Error / Loading States */}
      {error && (
        <div className="gs-panel" style={{ padding: 24, marginBottom: 16 }}>
          <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 12 }}>
            <div style={{ display: 'flex', alignItems: 'center', gap: 10, color: 'var(--gs-bad)' }}>
              <ShieldAlert size={18} />
              <span>统计数据拉取失败：{error}</span>
            </div>
            <button type="button" className="gs-refresh-btn" onClick={() => void fetchStats(true)}>
              重试
            </button>
          </div>
        </div>
      )}

      {loading && !data && (
        <div className="gs-panel" style={{ padding: 20 }}>
          <div className="gs-skeleton-grid">
            {Array.from({ length: 8 }).map((_, i) => (
              <div key={i} className="gs-skeleton-bar" />
            ))}
          </div>
        </div>
      )}

      {/* TAB 1: Character Detailed Leaderboard (Flagship Table) */}
      {data && viewTab === 'heroes' && (
        <section className="gs-panel" aria-label="角色深度排行表">
          <div className="gs-panel-head">
            <h2 className="gs-panel-title">
              <span>{slotMeta.heading}</span>
            </h2>
            <div className="gs-panel-badge">
              按{SORT_LABELS[sortKey]}
              {sortDir === 'asc' ? '升序' : '降序'} · {fmtInt(data.overview.totalPicks)} 人次
              {effectiveMinMatches > 0 ? ` · ≥ ${fmtInt(effectiveMinMatches)} 人次` : ' · 全角色'} · 显示{' '}
              {filteredHeroes.length} / {data.heroes.length} 角色
            </div>
          </div>

          <div className="gs-table-scroll">
            <table className="gs-table">
              <thead>
                <tr>
                  <th className="is-center" style={{ width: 42 }}>#</th>
                  <th className="is-left" style={{ minWidth: 168 }}>角色（点击展开明细）</th>
                  <th style={{ minWidth: 150 }}>
                    <button
                      type="button"
                      className={`gs-sort-btn ${sortKey === 'pickRate' ? 'is-active' : ''}`}
                      onClick={() => handleSort('pickRate')}
                    >
                      <span>出场率</span>
                      {renderSortIcon('pickRate')}
                    </button>
                  </th>
                  <th>
                    <button
                      type="button"
                      className={`gs-sort-btn ${sortKey === 'matches' ? 'is-active' : ''}`}
                      onClick={() => handleSort('matches')}
                    >
                      <span>场数</span>
                      {renderSortIcon('matches')}
                    </button>
                  </th>
                  <th>
                    <button
                      type="button"
                      className={`gs-sort-btn ${sortKey === 'picks' ? 'is-active' : ''}`}
                      onClick={() => handleSort('picks')}
                    >
                      <span>人次</span>
                      {renderSortIcon('picks')}
                    </button>
                  </th>
                  <th>
                    <button
                      type="button"
                      className={`gs-sort-btn ${sortKey === 'winRate' ? 'is-active' : ''}`}
                      onClick={() => handleSort('winRate')}
                    >
                      <span>胜率</span>
                      {renderSortIcon('winRate')}
                    </button>
                  </th>
                  <th title="来自已深度解析的回放战报">
                    <button
                      type="button"
                      className={`gs-sort-btn ${sortKey === 'avgTurns' ? 'is-active' : ''}`}
                      onClick={() => handleSort('avgTurns')}
                    >
                      <span>平均轮次</span>
                      {renderSortIcon('avgTurns')}
                    </button>
                  </th>
                  <th title="来自已深度解析的回放战报">
                    <button
                      type="button"
                      className={`gs-sort-btn ${sortKey === 'avgDeaths' ? 'is-active' : ''}`}
                      onClick={() => handleSort('avgDeaths')}
                    >
                      <span>平均倒地</span>
                      {renderSortIcon('avgDeaths')}
                    </button>
                  </th>
                  <th title="来自已深度解析的回放战报">
                    <button
                      type="button"
                      className={`gs-sort-btn ${sortKey === 'avgDamage' ? 'is-active' : ''}`}
                      onClick={() => handleSort('avgDamage')}
                    >
                      <span>平均伤害</span>
                      {renderSortIcon('avgDamage')}
                    </button>
                  </th>
                  <th title="来自已深度解析的回放战报">
                    <button
                      type="button"
                      className={`gs-sort-btn ${sortKey === 'avgTransfer' ? 'is-active' : ''}`}
                      onClick={() => handleSort('avgTransfer')}
                    >
                      <span>平均转账</span>
                      {renderSortIcon('avgTransfer')}
                    </button>
                  </th>
                  <th title="来自实时观战局角色面板快照">
                    <button
                      type="button"
                      className={`gs-sort-btn ${sortKey === 'avgAttack' ? 'is-active' : ''}`}
                      onClick={() => handleSort('avgAttack')}
                    >
                      <span>平均攻击</span>
                      {renderSortIcon('avgAttack')}
                    </button>
                  </th>
                  <th>
                    <button
                      type="button"
                      className={`gs-sort-btn ${sortKey === 'giveUpRate' ? 'is-active' : ''}`}
                      onClick={() => handleSort('giveUpRate')}
                    >
                      <span>拔线率</span>
                      {renderSortIcon('giveUpRate')}
                    </button>
                  </th>
                  <th title="全库已同步账号累计生涯出场数">
                    <button
                      type="button"
                      className={`gs-sort-btn ${sortKey === 'careerFights' ? 'is-active' : ''}`}
                      onClick={() => handleSort('careerFights')}
                    >
                      <span>生涯总场</span>
                      {renderSortIcon('careerFights')}
                    </button>
                  </th>
                </tr>
              </thead>
              <tbody>
                {filteredHeroes.length === 0 ? (
                  <tr>
                    <td colSpan={13} className="gs-empty-box">
                      当前筛选条件下没有匹配的角色，可尝试切换为「显示全部角色」或清空搜索词。
                    </td>
                  </tr>
                ) : (
                  filteredHeroes.map((h, idx) => {
                    const rank = idx + 1;
                    const expanded = expandedHeroId === h.heroId;
                    const barWidth = Math.min(100, (h.pickRate / maxPickRate) * 100);
                    const wrTone = winRateTone(h.winRate);
                    const tTone = turnsTone(h.avgTurns);
                    const dTone = deathsTone(h.avgDeaths);
                    const gTone = giveUpTone(h.giveUpRate);

                    return (
                      <React.Fragment key={h.heroId}>
                        <tr
                          className={`gs-hero-row ${expanded ? 'is-expanded' : ''}`}
                          onClick={() => setExpandedHeroId(expanded ? null : h.heroId)}
                        >
                          <td className="is-center">
                            <span
                              className={`gs-rank-num ${
                                rank === 1 ? 'is-top1' : rank === 2 ? 'is-top2' : rank === 3 ? 'is-top3' : ''
                              }`}
                            >
                              {rank}
                            </span>
                          </td>
                          <td className="is-left">
                            <div className="gs-hero-cell">
                              <img
                                src={heroAvatarUrl(h.heroId)}
                                alt={h.name}
                                className="gs-hero-avatar"
                                loading="lazy"
                              />
                              <div className="gs-hero-name-wrap">
                                <span className="gs-hero-name">{h.name}</span>
                                {h.slang && h.slang !== h.name && (
                                  <span className="gs-hero-slang">{h.slang}</span>
                                )}
                              </div>
                              <ChevronDown size={14} className="gs-expand-chevron" />
                            </div>
                          </td>
                          <td>
                            <div className="gs-rate-cell">
                              <span className="gs-rate-pct">{fmtPct(h.pickRate, 1)}</span>
                              <div className="gs-rate-track">
                                <div
                                  className="gs-rate-fill"
                                  style={{
                                    width: `${barWidth.toFixed(1)}%`,
                                    background: heroBarColor(h.heroId),
                                  }}
                                />
                              </div>
                            </div>
                          </td>
                          <td>{fmtInt(h.matches)}</td>
                          <td>{fmtInt(h.picks)}</td>
                          <td>
                            <span className={`gs-win-text ${wrTone}`}>{fmtPct(h.winRate, 1)}</span>
                          </td>
                          <td>
                            {h.avgTurns !== null ? (
                              tTone ? (
                                <span className={`gs-pill-num ${tTone}`}>{fmtNum(h.avgTurns, 2)}</span>
                              ) : (
                                fmtNum(h.avgTurns, 2)
                              )
                            ) : (
                              <span className="gs-muted">—</span>
                            )}
                          </td>
                          <td>
                            {h.avgDeaths !== null ? (
                              dTone ? (
                                <span className={`gs-pill-num ${dTone}`}>{fmtNum(h.avgDeaths, 2)}</span>
                              ) : (
                                fmtNum(h.avgDeaths, 2)
                              )
                            ) : (
                              <span className="gs-muted">—</span>
                            )}
                          </td>
                          <td>
                            {h.avgDamage !== null ? (
                              <strong>{fmtNum(h.avgDamage, 1)}</strong>
                            ) : (
                              <span className="gs-muted">—</span>
                            )}
                          </td>
                          <td>
                            {h.avgTransfer !== null ? (
                              fmtNum(h.avgTransfer, 1)
                            ) : (
                              <span className="gs-muted">—</span>
                            )}
                          </td>
                          <td>
                            {h.avgAttack !== null ? (
                              fmtNum(h.avgAttack, 2)
                            ) : (
                              <span className="gs-muted">—</span>
                            )}
                          </td>
                          <td>
                            {h.giveUpRate !== null ? (
                              <span className={`gs-win-text ${gTone}`}>{fmtPct(h.giveUpRate, 2)}</span>
                            ) : (
                              <span className="gs-muted">—</span>
                            )}
                          </td>
                          <td className="gs-muted">{fmtInt(h.career.fightCount)}</td>
                        </tr>

                        {/* Expandable Inline Hero Deep Detail Drawer */}
                        {expanded && (
                          <tr className="gs-detail-row">
                            <td colSpan={13}>
                              <div className="gs-detail-drawer">
                                {/* Column A: 4-Slot Distribution & Win Rate */}
                                <div className="gs-detail-box">
                                  <h4>
                                    <span>四号位出场与胜率分布</span>
                                    <span>全号位合计 {fmtInt(h.slotStats.reduce((s, x) => s + x.picks, 0))} 人次</span>
                                  </h4>
                                  <div className="gs-slot-bars">
                                    {h.slotStats.map((st) => (
                                      <div key={st.slot} className="gs-slot-bar-item">
                                        <strong>{st.label}</strong>
                                        <div className="gs-rate-track">
                                          <div
                                            className="gs-rate-fill"
                                            style={{
                                              width: `${Math.min(100, st.share).toFixed(1)}%`,
                                              background: st.slot >= 2 ? '#e11d48' : '#2563eb',
                                            }}
                                          />
                                        </div>
                                        <span className="gs-muted" style={{ textAlign: 'right' }}>
                                          {fmtPct(st.share, 0)}
                                        </span>
                                        <strong
                                          className={`gs-win-text ${winRateTone(st.winRate)}`}
                                          style={{ textAlign: 'right' }}
                                        >
                                          {fmtPct(st.winRate, 1)}
                                        </strong>
                                      </div>
                                    ))}
                                  </div>

                                  <div className="gs-mini-metrics" style={{ marginTop: 4 }}>
                                    <div className="gs-mini-metric">
                                      <span>全库拥有率</span>
                                      <strong>{fmtPct(h.career.ownedRate, 1)}</strong>
                                    </div>
                                    <div className="gs-mini-metric">
                                      <span>终突普及率</span>
                                      <strong>{fmtPct(h.career.breakthroughRate, 1)}</strong>
                                    </div>
                                    <div className="gs-mini-metric">
                                      <span>均合作等级</span>
                                      <strong>Lv.{fmtNum(h.career.avgPveLevel, 1)}</strong>
                                    </div>
                                  </div>
                                </div>

                                {/* Column B: Deep Combat & Live Panel Metrics */}
                                <div className="gs-detail-box">
                                  <h4>
                                    <span>深度战局与面板指标</span>
                                    <span>
                                      深度样本 {fmtInt(h.deepSamples)} · 实时面板 {fmtInt(h.liveSamples)}
                                    </span>
                                  </h4>
                                  <div className="gs-mini-metrics">
                                    <div className="gs-mini-metric">
                                      <span>平均承伤</span>
                                      <strong>{fmtNum(h.avgTaken, 1)}</strong>
                                    </div>
                                    <div className="gs-mini-metric">
                                      <span>平均治疗</span>
                                      <strong>{fmtNum(h.avgHealing, 1)}</strong>
                                    </div>
                                    <div className="gs-mini-metric">
                                      <span>平均击杀</span>
                                      <strong>{fmtNum(h.avgKills, 2)}</strong>
                                    </div>
                                    <div className="gs-mini-metric">
                                      <span>均单次高伤</span>
                                      <strong>{fmtNum(h.avgMaxHit, 1)}</strong>
                                    </div>
                                    <div className="gs-mini-metric">
                                      <span>平均掷 6</span>
                                      <strong>{fmtNum(h.avgDiceSix, 2)} 次</strong>
                                    </div>
                                    <div className="gs-mini-metric">
                                      <span>平均移动</span>
                                      <strong>{fmtNum(h.avgMovement, 1)} 格</strong>
                                    </div>
                                    <div className="gs-mini-metric">
                                      <span>平均防御</span>
                                      <strong>{fmtNum(h.avgDefense, 2)}</strong>
                                    </div>
                                    <div className="gs-mini-metric">
                                      <span>平均血量上限</span>
                                      <strong>{fmtNum(h.avgMaxHp, 1)}</strong>
                                    </div>
                                    <div className="gs-mini-metric">
                                      <span>均结算星币</span>
                                      <strong>{fmtNum(h.avgGold, 1)}</strong>
                                    </div>
                                  </div>
                                </div>

                                {/* Column C: Hero Top Chips */}
                                <div className="gs-detail-box">
                                  <h4>
                                    <span>该角色热门筹码 Top 6</span>
                                    <span>实时局 & 深度回放</span>
                                  </h4>
                                  {h.topChips.length === 0 ? (
                                    <div className="gs-muted" style={{ fontSize: 12.5, padding: '12px 0' }}>
                                      该角色在当前筛选条件下暂无筹码携带样本。
                                    </div>
                                  ) : (
                                    <div className="gs-chip-list">
                                      {h.topChips.map((chip) => (
                                        <div key={chip.chipId} className="gs-chip-pill" title={chip.desc || chip.name}>
                                          <div className="gs-chip-name-wrap">
                                            {chip.quality && (
                                              <span className={`gs-quality-dot ${qualityClass(chip.quality)}`}>
                                                {chip.quality}
                                              </span>
                                            )}
                                            <strong>{chip.name}</strong>
                                          </div>
                                          <span className="gs-muted">
                                            {fmtInt(chip.count)} 次 ({fmtPct(chip.pickRate, 1)})
                                          </span>
                                        </div>
                                      ))}
                                    </div>
                                  )}
                                </div>
                              </div>
                            </td>
                          </tr>
                        )}
                      </React.Fragment>
                    );
                  })
                )}
              </tbody>
            </table>
          </div>
        </section>
      )}

      {/* TAB 2: 4-Slot Comparison Matrix */}
      {data && viewTab === 'slots' && (
        <>
          <section className="gs-slot-cards" aria-label="四号位汇总">
            {data.overview.slotTotals.map((st) => (
              <div key={st.slot} className="gs-slot-card">
                <div className="gs-slot-card-head">
                  <span>{st.label}</span>
                  <span className="gs-panel-badge">{st.slot < 2 ? '前置位' : '后置位'}</span>
                </div>
                <div className="gs-kpi-val" style={{ fontSize: 22 }}>
                  {fmtInt(st.picks)} <span style={{ fontSize: 12, fontWeight: 500 }} className="gs-muted">人次</span>
                </div>
                <div className="gs-kpi-sub">
                  综合胜率：<strong className={`gs-win-text ${winRateTone(st.winRate)}`}>{fmtPct(st.winRate, 1)}</strong>
                </div>
              </div>
            ))}
          </section>

          <section className="gs-panel" aria-label="角色四号位对比矩阵">
            <div className="gs-panel-head">
              <h2 className="gs-panel-title">全角色 1·2·3·4 号位出场偏好与胜率矩阵</h2>
              <span className="gs-panel-badge">展示各角色在不同站位的出场占比与真实胜率</span>
            </div>
            <div className="gs-table-scroll">
              <table className="gs-table" style={{ minWidth: 820 }}>
                <thead>
                  <tr>
                    <th className="is-left">角色</th>
                    <th>1号位（胜率 / 占比）</th>
                    <th>2号位（胜率 / 占比）</th>
                    <th>3号位（胜率 / 占比）</th>
                    <th>4号位（胜率 / 占比）</th>
                    <th>前置位倾向</th>
                    <th>后置位倾向</th>
                  </tr>
                </thead>
                <tbody>
                  {[...data.heroes]
                    .sort((a, b) => {
                      const sa = a.slotStats.reduce((x, s) => x + s.picks, 0);
                      const sb = b.slotStats.reduce((x, s) => x + s.picks, 0);
                      return sb - sa;
                    })
                    .filter((h) => {
                      if (!query.trim()) return true;
                      const q = query.trim().toLowerCase();
                      return (
                        h.name.toLowerCase().includes(q) ||
                        h.slang.toLowerCase().includes(q) ||
                        h.aliases.some((a) => a.toLowerCase().includes(q))
                      );
                    })
                    .map((h) => {
                      const frontShare = (h.slotStats[0]?.share || 0) + (h.slotStats[1]?.share || 0);
                      const backShare = (h.slotStats[2]?.share || 0) + (h.slotStats[3]?.share || 0);
                      return (
                        <tr key={h.heroId} className="gs-hero-row" style={{ cursor: 'default' }}>
                          <td className="is-left">
                            <div className="gs-hero-cell">
                              <img src={heroAvatarUrl(h.heroId)} alt={h.name} className="gs-hero-avatar" loading="lazy" />
                              <div className="gs-hero-name-wrap">
                                <span className="gs-hero-name">{h.name}</span>
                                {h.slang && h.slang !== h.name && <span className="gs-hero-slang">{h.slang}</span>}
                              </div>
                            </div>
                          </td>
                          {h.slotStats.map((st) => (
                            <td key={st.slot}>
                              <div className="gs-matrix-cell">
                                <strong className={`gs-win-text ${winRateTone(st.winRate)}`}>
                                  {fmtPct(st.winRate, 1)}
                                </strong>
                                <span>
                                  {fmtPct(st.share, 0)} · {fmtInt(st.picks)}次
                                </span>
                              </div>
                            </td>
                          ))}
                          <td>
                            <span className={frontShare >= 60 ? 'gs-pill-num is-good' : 'gs-muted'}>
                              {fmtPct(frontShare, 0)}
                            </span>
                          </td>
                          <td>
                            <span className={backShare >= 60 ? 'gs-pill-num is-warn' : 'gs-muted'}>
                              {fmtPct(backShare, 0)}
                            </span>
                          </td>
                        </tr>
                      );
                    })}
                </tbody>
              </table>
            </div>
          </section>
        </>
      )}

      {/* TAB 3: Maps & Hot Chips Meta */}
      {data && viewTab === 'meta' && (
        <section className="gs-two-col">
          {/* Left: Arena / Map Popularity & Avg Rounds */}
          <div className="gs-panel">
            <div className="gs-panel-head">
              <h2 className="gs-panel-title">
                <MapPin size={16} />
                <span>地图热度与轮次分布</span>
              </h2>
              <span className="gs-panel-badge">{data.maps.length} 张已收录地图</span>
            </div>
            <div className="gs-map-list">
              {data.maps.length === 0 ? (
                <div className="gs-empty-box">当前时间范围内暂无带地图 ID 的对局或观战样本。</div>
              ) : (
                data.maps.map((m) => (
                  <div key={m.arenaId} className="gs-map-item">
                    <div className="gs-map-top">
                      <div>
                        <span className="gs-map-name">{m.name}</span>
                        <span className="gs-muted" style={{ fontSize: 12, marginLeft: 8 }}>
                          #{m.arenaId}
                        </span>
                        {arenaId === 0 && m.matchCount > 0 && (
                          <button
                            type="button"
                            className="gs-map-focus-btn"
                            onClick={() => {
                              setArenaId(m.arenaId);
                              setViewTab('heroes');
                            }}
                          >
                            看这张图的角色排行
                          </button>
                        )}
                      </div>
                      <strong>
                        {fmtInt(m.totalCount)} 局 <span className="gs-muted">({fmtPct(m.shareRate, 1)})</span>
                      </strong>
                    </div>

                    <div className="gs-rate-track" style={{ height: 6 }}>
                      <div
                        className="gs-rate-fill"
                        style={{
                          width: `${Math.min(100, m.shareRate).toFixed(1)}%`,
                          background: '#2563eb',
                        }}
                      />
                    </div>

                    <div className="gs-map-meta-row">
                      <span>实时观测 {fmtInt(m.roomCount)} 局</span>
                      <span>·</span>
                      <span>结算收录 {fmtInt(m.matchCount)} 局</span>
                      {m.avgRound !== null && (
                        <>
                          <span>·</span>
                          <span>平均进度 {fmtNum(m.avgRound, 2)} 轮</span>
                        </>
                      )}
                      {m.winRate !== null && (
                        <>
                          <span>·</span>
                          <span className="gs-win-text is-good">胜率 {fmtPct(m.winRate, 1)}</span>
                        </>
                      )}
                    </div>

                    {m.topHeroes.length > 0 && (
                      <div className="gs-avatar-strip">
                        <span className="gs-muted" style={{ fontSize: 11.5 }}>常选角色：</span>
                        {m.topHeroes.map((mh) => (
                          <span key={mh.heroId} className="gs-mini-hero-tag">
                            <img src={heroAvatarUrl(mh.heroId)} alt={mh.name} loading="lazy" />
                            <span>{mh.name}</span>
                            <span className="gs-muted">{fmtInt(mh.count)}</span>
                          </span>
                        ))}
                      </div>
                    )}
                  </div>
                ))
              )}
            </div>
          </div>

          {/* Right: Hot Chips Meta Leaderboard */}
          <div className="gs-panel">
            <div className="gs-panel-head">
              <h2 className="gs-panel-title">
                <Cpu size={16} />
                <span>热门筹码选用排行</span>
              </h2>
              <span className="gs-panel-badge">样本 {fmtInt(data.overview.chipSamplePlayers)} 人次</span>
            </div>

            <div className="gs-chip-filter-bar">
              {['all', '金', '紫', '蓝'].map((q) => (
                <button
                  key={q}
                  type="button"
                  className={`gs-seg-btn ${chipQualityFilter === q ? 'is-active' : ''}`}
                  onClick={() => setChipQualityFilter(q)}
                >
                  {q === 'all' ? '全部品质' : `${q}色筹码`}
                </button>
              ))}
              <select
                className="gs-select"
                style={{ height: 30, marginLeft: 'auto' }}
                value={chipTagFilter}
                onChange={(e) => setChipTagFilter(e.target.value)}
              >
                <option value="all">全部定位</option>
                <option value="Attack">攻击向</option>
                <option value="Card">卡牌向</option>
                <option value="Tank">防御生存</option>
                <option value="Support">经济辅助</option>
                <option value="Generic">通用机制</option>
              </select>
            </div>

            <div>
              {filteredChips.length === 0 ? (
                <div className="gs-empty-box">当前筛选条件下暂无筹码统计样本。</div>
              ) : (
                filteredChips.map((c, idx) => (
                  <div key={c.chipId} className="gs-chip-table-row">
                    <span className={`gs-rank-num ${idx < 3 ? `is-top${idx + 1}` : ''}`}>{idx + 1}</span>
                    <div style={{ minWidth: 0 }}>
                      <div className="gs-chip-name-wrap">
                        {c.quality && (
                          <span className={`gs-quality-dot ${qualityClass(c.quality)}`}>{c.quality}</span>
                        )}
                        <strong>{c.name}</strong>
                        <span className="gs-muted" style={{ fontSize: 11 }}>
                          {chipTagLabel(c.tag)}
                        </span>
                      </div>
                      {c.desc && (
                        <div className="gs-chip-desc" title={c.desc}>
                          {c.desc}
                        </div>
                      )}
                    </div>
                    <div>
                      <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: 11.5, marginBottom: 3 }}>
                        <strong>{fmtInt(c.count)}</strong>
                        <span className="gs-muted">{fmtPct(c.pickRate, 1)}</span>
                      </div>
                      <div className="gs-rate-track" style={{ height: 5 }}>
                        <div
                          className="gs-rate-fill"
                          style={{
                            width: `${Math.min(100, c.pickRate * 2.2).toFixed(1)}%`,
                            background: c.quality === '金' ? '#d97706' : c.quality === '紫' ? '#9333ea' : '#2563eb',
                          }}
                        />
                      </div>
                    </div>
                    <div className="gs-avatar-strip">
                      {c.topHeroes.map((th) => (
                        <span key={th.heroId} className="gs-mini-hero-tag" title={`${th.name}：${th.count} 次`}>
                          <img src={heroAvatarUrl(th.heroId)} alt={th.name} loading="lazy" />
                          <span>{th.name}</span>
                        </span>
                      ))}
                    </div>
                  </div>
                ))
              )}
            </div>
          </div>
        </section>
      )}

      {/* TAB 4: Hero Pair Synergies & 30-Day Activity Trend */}
      {data && viewTab === 'synergy' && (
        <section className="gs-syn-grid">
          {/* Left: Top Duo Combinations */}
          <div className="gs-panel">
            <div className="gs-panel-head">
              <h2 className="gs-panel-title">
                <Swords size={16} />
                <span>热门与高胜率双人组合</span>
              </h2>
              <div className="gs-seg-group">
                <button
                  type="button"
                  className={`gs-seg-btn ${synSort === 'matches' ? 'is-active' : ''}`}
                  onClick={() => setSynSort('matches')}
                >
                  按同场频次
                </button>
                <button
                  type="button"
                  className={`gs-seg-btn ${synSort === 'winRate' ? 'is-active' : ''}`}
                  onClick={() => setSynSort('winRate')}
                >
                  按共同胜率
                </button>
              </div>
            </div>

            <div>
              {sortedSynergies.length === 0 ? (
                <div className="gs-empty-box">当前筛选条件下暂无足够样本的双人组合记录。</div>
              ) : (
                sortedSynergies.map((pair, idx) => (
                  <div key={`${pair.heroA}-${pair.heroB}`} className="gs-pair-row">
                    <span className={`gs-rank-num ${idx < 3 ? `is-top${idx + 1}` : ''}`}>{idx + 1}</span>
                    <div className="gs-pair-heroes">
                      <img src={heroAvatarUrl(pair.heroA)} alt={pair.nameA} className="gs-hero-avatar" loading="lazy" />
                      <strong>{pair.nameA}</strong>
                      <span className="gs-pair-plus">+</span>
                      <img src={heroAvatarUrl(pair.heroB)} alt={pair.nameB} className="gs-hero-avatar" loading="lazy" />
                      <strong>{pair.nameB}</strong>
                    </div>
                    <span style={{ textAlign: 'right' }}>{fmtInt(pair.matches)} 场</span>
                    <span className="gs-muted" style={{ textAlign: 'right' }}>
                      {fmtPct(pair.pickRate, 1)}
                    </span>
                    <span style={{ textAlign: 'right' }}>
                      <span className={`gs-pill-num ${winRateTone(pair.winRate) || 'is-good'}`}>
                        {fmtPct(pair.winRate, 1)}
                      </span>
                    </span>
                  </div>
                ))
              )}
            </div>
          </div>

          {/* Right: 30-Day Activity & Win Rate Trend */}
          <div className="gs-panel">
            <div className="gs-panel-head">
              <h2 className="gs-panel-title">
                <Activity size={16} />
                <span>近 30 个活跃日采集趋势</span>
              </h2>
              <span className="gs-panel-badge">悬停柱条查看当日详情</span>
            </div>

            <div className="gs-trend-wrap">
              {data.dailyTrend.length === 0 ? (
                <div className="gs-empty-box">暂无按日分布的对局记录。</div>
              ) : (
                <>
                  <div className="gs-trend-bars">
                    {data.dailyTrend.map((pt, idx) => {
                      const heightPct = Math.max(4, (pt.matches / maxDailyMatches) * 100);
                      const isActive =
                        activeTrendIdx === idx ||
                        (activeTrendIdx === null && idx === data.dailyTrend.length - 1);
                      return (
                        <div
                          key={pt.date}
                          className={`gs-trend-col ${isActive ? 'is-active' : ''}`}
                          onMouseEnter={() => setActiveTrendIdx(idx)}
                          onClick={() => setActiveTrendIdx(idx)}
                          title={`${pt.date}：${pt.matches} 场 · 胜率 ${pt.winRate}%`}
                        >
                          <div className="gs-trend-bar" style={{ height: `${heightPct.toFixed(1)}%` }} />
                        </div>
                      );
                    })}
                  </div>
                  <div className="gs-trend-axis">
                    <span>{data.dailyTrend[0]?.date}</span>
                    <span>{data.dailyTrend[Math.floor(data.dailyTrend.length / 2)]?.date}</span>
                    <span>{data.dailyTrend[data.dailyTrend.length - 1]?.date}</span>
                  </div>

                  {activeTrendPoint && (
                    <div className="gs-trend-focus">
                      <strong>{activeTrendPoint.date}</strong>
                      <span>
                        收录 <strong>{fmtInt(activeTrendPoint.matches)}</strong> 场
                      </span>
                      <span>
                        人次 <strong>{fmtInt(activeTrendPoint.picks)}</strong>
                      </span>
                      <span className="gs-win-text is-good">胜率 {fmtPct(activeTrendPoint.winRate, 1)}</span>
                      <span className="gs-muted">拔线 {fmtPct(activeTrendPoint.giveUpRate, 2)}</span>
                    </div>
                  )}
                </>
              )}
            </div>
          </div>
        </section>
      )}

      {/* Transparent Methodology Footnote */}
      <footer className="gs-footnote">
        <strong>口径说明：</strong>
        1. 「场数 / 人次 / 胜率 / 拔线率」来自星枢 QQ Bot 全库采集并按 <code>replayId</code> 严格去重的真实对局记录（自动剔除人机 AI）；
        2. 「平均轮次 / 平均倒地 / 平均伤害 / 平均转账 / 承伤 / 治疗 / 击杀 / 最高单伤 / 掷6」来自已深度解析的回放战报样本（无深度样本的角色显示 <code>—</code>，绝不编造）；
        3. 「平均攻击 / 防御 / 血量上限 / 热门筹码 / 地图进度」来自星枢云端观战系统记录的实时对局快照；
        4. 「生涯总场」合并已同步账号生涯快照、同步后新增对局与全库已录玩家对局（与 QQ Bot 趴总排行同口径）；「拥有率 / 终突率」基于已同步账号实际持有角色统计；全页仅公开聚合指标，不暴露任何玩家个人账号与隐私。
      </footer>
    </div>
  );
};
