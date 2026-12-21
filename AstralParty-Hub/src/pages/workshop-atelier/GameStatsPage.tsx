import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  Activity,
  ArrowDown,
  ArrowUp,
  ArrowUpDown,
  BarChart3,
  Calendar,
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

/* ── Canonical 5-Difficulty + Unknown Tokens (aligned with QQ Bot difficulty-meta.js) ── */

type DifficultyKey = 'all' | 'extreme' | 'crazy' | 'nightmare' | 'hard' | 'normal' | 'unknown';
type ConcreteDifficultyKey = Exclude<DifficultyKey, 'all'>;

interface DifficultyMetaItem {
  key: DifficultyKey;
  id: number | null;
  label: string;
  short: string;
  cssVar: string;
  hex: string;
}

const CONCRETE_DIFFICULTIES: Array<DifficultyMetaItem & { key: ConcreteDifficultyKey }> = [
  { key: 'extreme', id: 4, label: '极限', short: '极', cssVar: 'var(--gs-diff-extreme)', hex: '#d97706' },
  { key: 'crazy', id: 3, label: '疯狂', short: '疯', cssVar: 'var(--gs-diff-crazy)', hex: '#e11d48' },
  { key: 'nightmare', id: 2, label: '噩梦', short: '噩', cssVar: 'var(--gs-diff-nightmare)', hex: '#7c3aed' },
  { key: 'hard', id: 1, label: '困难', short: '困', cssVar: 'var(--gs-diff-hard)', hex: '#2563eb' },
  { key: 'normal', id: 0, label: '普通', short: '普', cssVar: 'var(--gs-diff-normal)', hex: '#059669' },
  { key: 'unknown', id: -1, label: '未确定', short: '未定', cssVar: 'var(--gs-diff-unknown)', hex: '#64748b' },
];

const DIFFICULTY_OPTIONS: DifficultyMetaItem[] = [
  { key: 'all', id: null, label: '全难度', short: '全', cssVar: 'var(--gs-accent)', hex: '#e11d48' },
  ...CONCRETE_DIFFICULTIES,
];

const DIFFICULTY_MAP: Record<DifficultyKey, DifficultyMetaItem> = DIFFICULTY_OPTIONS.reduce(
  (acc, item) => {
    acc[item.key] = item;
    return acc;
  },
  {} as Record<DifficultyKey, DifficultyMetaItem>,
);

const VALID_DIFFICULTY_KEYS = new Set<DifficultyKey>(DIFFICULTY_OPTIONS.map((d) => d.key));

function normalizeDifficultyParam(raw: string | null): DifficultyKey {
  const s = (raw || 'all').trim().toLowerCase();
  return VALID_DIFFICULTY_KEYS.has(s as DifficultyKey) ? (s as DifficultyKey) : 'all';
}

/* ── API Response Types ─────────────────────────────────────────────────── */

type DifficultyBreakdownMap = Record<ConcreteDifficultyKey, number>;

interface HeroSlotStat {
  slot: number;
  label: string;
  picks: number;
  wins: number;
  winRate: number | null;
  share: number;
}

interface HeroDifficultyStat {
  key: ConcreteDifficultyKey;
  difficulty: number;
  label: string;
  short: string;
  picks: number;
  wins: number;
  winRate: number | null;
  giveUpRate: number | null;
  share: number;
  avgTurns: number | null;
  avgDamage: number | null;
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
  difficultyStats?: HeroDifficultyStat[];
  topChips: HeroChipUsage[];
  career: HeroCareerInfo;
}

interface MapHeroBrief {
  heroId: number;
  name: string;
  slang: string;
  count: number;
}

interface MapDifficultyDetail {
  key: ConcreteDifficultyKey;
  difficulty: number;
  label: string;
  short: string;
  matchCount: number;
  roomCount: number;
  totalCount: number;
  shareRate: number;
  winRate: number | null;
  giveUpRate: number | null;
  avgTurns: number | null;
  avgRound: number | null;
}

interface MapStatRow {
  arenaId: number;
  name: string;
  matchCount: number;
  coopMatchCount?: number;
  pvpMatchCount?: number;
  roomCount: number;
  totalCount: number;
  shareRate: number;
  matchShareRate?: number;
  avgRound: number | null;
  avgTurns?: number | null;
  winRate: number | null;
  giveUpRate?: number | null;
  difficulties: Array<{ difficulty: number; label: string; count: number }>;
  difficultyBreakdown?: DifficultyBreakdownMap;
  difficultyRoomBreakdown?: DifficultyBreakdownMap;
  difficultyDetails?: MapDifficultyDetail[];
  topHeroes: MapHeroBrief[];
}

interface DifficultySummaryRow {
  key: ConcreteDifficultyKey;
  difficulty: number;
  label: string;
  short: string;
  matches: number;
  picks: number;
  shareRate: number;
  winRate: number | null;
  giveUpRate: number | null;
  deepSamples: number;
  avgTurns: number | null;
  avgDeaths: number | null;
  avgDamage: number | null;
  liveRooms: number;
}

interface MonthlySummaryRow {
  month: string;
  label: string;
  startDate: string;
  endDate: string;
  daysInMonth: number;
  isCurrent: boolean;
  matches: number;
  coopMatches: number;
  pvpMatches: number;
  picks: number;
  winRate: number | null;
  giveUpRate: number | null;
  difficultyBreakdown: DifficultyBreakdownMap;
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
  day?: number;
  matches: number;
  picks: number;
  winRate: number;
  giveUpRate: number;
  difficulties?: DifficultyBreakdownMap;
  isFuture?: boolean;
}

interface OfficialAllTimeInfo {
  totalCareerFights: number;
  syncedAccountsCount: number;
  publicPlayersCount: number;
  uniqueTrackedUids: number;
  allTimeUniqueMatches: number;
  allTimeTotalPicks: number;
  allTimeRawRecords: number;
  allTimeEarliestMatchAt: number | null;
  allTimeLatestMatchAt: number | null;
  currentMonth: string;
  currentMonthLabel: string;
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
  difficultyBreakdown?: DifficultyBreakdownMap;
  difficultySummary?: DifficultySummaryRow[];
  officialAllTime?: OfficialAllTimeInfo;
  slotTotals: Array<{ slot: number; label: string; picks: number; wins: number; winRate: number | null }>;
  recommendedMinMatches: number;
}

interface StatsFiltersInfo {
  slot: string;
  mode: string;
  days: number;
  arenaId: number;
  difficulty?: DifficultyKey;
  difficultyLabel?: string;
  month?: string;
  monthLabel?: string;
  startDate?: string | null;
  endDate?: string | null;
  periodLabel?: string;
}

interface MatchStatsPayload {
  generatedAt: string;
  cacheTtlSeconds: number;
  filters: StatsFiltersInfo;
  overview: StatsOverview;
  heroes: HeroStatRow[];
  maps: MapStatRow[];
  mapDifficultyMatrix?: MapStatRow[];
  availableMonths?: MonthlySummaryRow[];
  chips: ChipStatRow[];
  synergies: SynergyRow[];
  dailyTrend: DailyTrendPoint[];
}

type SlotKey = 'all' | 'back' | 'front' | '0' | '1' | '2' | '3';
type ModeKey = 'all' | 'coop' | 'pvp';
type ViewTab = 'heroes' | 'overview' | 'maps' | 'slots' | 'synergy';
type MapMatrixSort = 'total' | 'extreme' | 'crazy' | 'nightmare' | 'hard' | 'normal' | 'winRate';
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
  careerFights: '官方生涯总场',
};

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
  const parts = new Intl.DateTimeFormat('en-CA', {
    timeZone: 'Asia/Shanghai',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).formatToParts(d);
  const g = (t: string) => parts.find((p) => p.type === t)?.value || '00';
  return `${g('year')}-${g('month')}-${g('day')}`;
}

function currentShanghaiMonth(): string {
  const parts = new Intl.DateTimeFormat('en-CA', {
    timeZone: 'Asia/Shanghai',
    year: 'numeric',
    month: '2-digit',
  }).formatToParts(new Date());
  const y = parts.find((p) => p.type === 'year')?.value || '2026';
  const m = parts.find((p) => p.type === 'month')?.value || '12';
  return `${y}-${m}`;
}

function prevMonthKey(ym: string): string {
  const m = /^(\d{4})-(\d{2})$/.exec(ym);
  if (!m) return '';
  const year = Number(m[1]);
  const month = Number(m[2]);
  if (month <= 1) return `${year - 1}-12`;
  return `${year}-${String(month - 1).padStart(2, '0')}`;
}

function formatMonthLabel(ym: string): string {
  const m = /^(\d{4})-(\d{2})$/.exec(ym);
  if (!m) return ym;
  return `${Number(m[1])}年${Number(m[2])}月`;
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

const MONTH_PARAM_RE = /^\d{4}-\d{2}$/;
const SMALL_MAP_SAMPLE = 100;
const statsCache = new Map<string, MatchStatsPayload>();

const statsKey = (
  slot: SlotKey,
  mode: ModeKey,
  days: number,
  arenaId: number,
  difficulty: DifficultyKey,
  month: string,
) => `${slot}:${mode}:${days}:${arenaId}:${difficulty}:${month}`;

async function requestStats(
  slot: SlotKey,
  mode: ModeKey,
  days: number,
  arenaId: number,
  difficulty: DifficultyKey,
  month: string,
  forceRefresh = false,
): Promise<MatchStatsPayload> {
  const qs = new URLSearchParams({ slot, mode, difficulty });
  if (month) {
    qs.set('month', month);
  } else {
    qs.set('days', String(days));
  }
  if (arenaId) qs.set('arenaId', String(arenaId));
  const res = await fetch(`${webApiBaseUrl()}/api/stats/matches?${qs.toString()}`, {
    cache: forceRefresh ? 'no-cache' : 'default',
  });
  if (!res.ok) {
    throw new Error(`HTTP ${res.status}`);
  }
  const payload = (await res.json()) as MatchStatsPayload;
  statsCache.set(statsKey(slot, mode, days, arenaId, difficulty, month), payload);
  return payload;
}

/* ── Reusable Stacked Daily Difficulty Trend Chart ─────────────────────── */

const StackedDailyTrendChart: React.FC<{
  points: DailyTrendPoint[];
  isMonthMode: boolean;
  activeDifficulty: DifficultyKey;
  title: string;
  badgeText: string;
}> = ({ points, isMonthMode, activeDifficulty, title, badgeText }) => {
  const [activeIdx, setActiveIdx] = useState<number | null>(null);

  useEffect(() => {
    setActiveIdx(null);
  }, [points]);

  const defaultIdx = useMemo(() => {
    for (let i = points.length - 1; i >= 0; i -= 1) {
      if (points[i].matches > 0) return i;
    }
    return Math.max(0, points.length - 1);
  }, [points]);

  const maxMatches = useMemo(() => Math.max(1, ...points.map((p) => p.matches)), [points]);
  const selectedPt = points.length ? points[Math.min(points.length - 1, Math.max(0, activeIdx ?? defaultIdx))] : null;

  return (
    <div className="gs-panel">
      <div className="gs-panel-head">
        <h2 className="gs-panel-title">
          <Activity size={16} />
          <span>{title}</span>
        </h2>
        <span className="gs-panel-badge">{badgeText}</span>
      </div>

      <div className="gs-trend-wrap">
        {points.length === 0 ? (
          <div className="gs-empty-box">当前筛选条件下暂无按日分布的对局记录。</div>
        ) : (
          <>
            <div className="gs-diff-legend" style={{ marginBottom: 8 }}>
              {CONCRETE_DIFFICULTIES.map((d) => (
                <span
                  key={d.key}
                  className="gs-diff-legend-item"
                  style={{
                    opacity: activeDifficulty === 'all' || activeDifficulty === d.key ? 1 : 0.38,
                  }}
                >
                  <span className="gs-diff-dot" style={{ background: d.cssVar }} />
                  <span>{d.label}</span>
                </span>
              ))}
            </div>

            <div className="gs-trend-bars-stacked">
              {points.map((pt, idx) => {
                const isSelected = (activeIdx ?? defaultIdx) === idx;
                const isFuture = Boolean(pt.isFuture && pt.matches === 0);
                const heightPct = pt.matches > 0 ? Math.max(5, (pt.matches / maxMatches) * 100) : 0;
                const dMap = pt.difficulties;
                const diffSum = dMap
                  ? CONCRETE_DIFFICULTIES.reduce((s, d) => s + (dMap[d.key] || 0), 0)
                  : 0;
                const dayNum = pt.day || Number(pt.date.slice(-2)) || idx + 1;
                const showTick =
                  isMonthMode && (dayNum === 1 || dayNum === 5 || dayNum === 10 || dayNum === 15 || dayNum === 20 || dayNum === 25 || dayNum === points.length);

                return (
                  <div
                    key={pt.date}
                    className={`gs-trend-col-stacked ${isSelected ? 'is-active' : ''}`}
                    onMouseEnter={() => setActiveIdx(idx)}
                    onClick={() => setActiveIdx(idx)}
                    title={
                      isFuture
                        ? `${pt.date}（尚未到达）`
                        : `${pt.date}：${fmtInt(pt.matches)} 场 · 胜率 ${fmtPct(pt.winRate, 1)}`
                    }
                  >
                    {pt.matches === 0 ? (
                      <div className={`gs-trend-stack-bar ${isFuture ? 'is-future' : 'is-zero'}`} />
                    ) : (
                      <div className="gs-trend-stack-bar" style={{ height: `${heightPct.toFixed(1)}%` }}>
                        {diffSum > 0 ? (
                          CONCRETE_DIFFICULTIES.slice()
                            .reverse()
                            .map((d) => {
                              const cnt = dMap?.[d.key] || 0;
                              if (cnt <= 0) return null;
                              const segPct = (cnt / diffSum) * 100;
                              return (
                                <div
                                  key={d.key}
                                  style={{
                                    height: `${segPct.toFixed(2)}%`,
                                    background: d.cssVar,
                                    width: '100%',
                                  }}
                                />
                              );
                            })
                        ) : (
                          <div style={{ height: '100%', width: '100%', background: 'var(--gs-accent)' }} />
                        )}
                      </div>
                    )}
                    {isMonthMode && (
                      <span className="gs-trend-day-tick">{showTick ? dayNum : ''}</span>
                    )}
                  </div>
                );
              })}
            </div>

            {!isMonthMode && (
              <div className="gs-trend-axis">
                <span>{points[0]?.date}</span>
                <span>{points[Math.floor(points.length / 2)]?.date}</span>
                <span>{points[points.length - 1]?.date}</span>
              </div>
            )}

            {selectedPt && (
              <div className="gs-trend-focus">
                <strong>{selectedPt.date}</strong>
                {selectedPt.isFuture && selectedPt.matches === 0 ? (
                  <span className="gs-muted">该日期尚未到达（本月统计覆盖全月自然日）</span>
                ) : (
                  <>
                    <span>
                      收录 <strong>{fmtInt(selectedPt.matches)}</strong> 场
                    </span>
                    <span>
                      人次 <strong>{fmtInt(selectedPt.picks)}</strong>
                    </span>
                    <span className="gs-win-text is-good">胜率 {fmtPct(selectedPt.winRate, 1)}</span>
                    <span className="gs-muted">拔线 {fmtPct(selectedPt.giveUpRate, 2)}</span>
                    {selectedPt.difficulties && (
                      <div className="gs-trend-focus-diffs">
                        {CONCRETE_DIFFICULTIES.map((d) => {
                          const cnt = selectedPt.difficulties?.[d.key] || 0;
                          if (cnt <= 0) return null;
                          return (
                            <span key={d.key} className={`gs-diff-badge diff-${d.key}`}>
                              <span>{d.label}</span>
                              <strong>{fmtInt(cnt)}</strong>
                            </span>
                          );
                        })}
                      </div>
                    )}
                  </>
                )}
              </div>
            )}
          </>
        )}
      </div>
    </div>
  );
};

/* ── Main Page Component ────────────────────────────────────────────────── */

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
  const initialDifficulty = normalizeDifficultyParam(searchParams.get('difficulty'));
  const initialMonth = ((): string => {
    const raw = (searchParams.get('month') || '').trim().toLowerCase();
    if (!raw || raw === 'all') return '';
    if (raw === 'current' || raw === 'this') return currentShanghaiMonth();
    return MONTH_PARAM_RE.test(raw) ? raw : '';
  })();
  const initialDays = ((): number => {
    if (initialMonth) return 0;
    const n = Number(searchParams.get('days') || '0');
    return n === 7 || n === 30 || n === 90 ? n : 0;
  })();
  const initialArena = ((): number => {
    const n = Number(searchParams.get('map') || '0');
    return Number.isInteger(n) && n > 0 ? n : 0;
  })();
  const initialTab = ((): ViewTab => {
    const raw = (searchParams.get('tab') || 'heroes').toLowerCase();
    if (raw === 'meta') return 'maps';
    return raw === 'overview' || raw === 'maps' || raw === 'slots' || raw === 'synergy' ? raw : 'heroes';
  })();

  const [slot, setSlot] = useState<SlotKey>(initialSlot);
  const [mode, setMode] = useState<ModeKey>(initialMode);
  const [difficulty, setDifficulty] = useState<DifficultyKey>(initialDifficulty);
  const [month, setMonth] = useState<string>(initialMonth);
  const [days, setDays] = useState<number>(initialDays);
  const [arenaId, setArenaId] = useState<number>(initialArena);
  const [viewTab, setViewTab] = useState<ViewTab>(initialTab);
  const [minFilterMode, setMinFilterMode] = useState<'recommended' | 'all' | '100'>('all');
  const [query, setQuery] = useState('');
  const [sortKey, setSortKey] = useState<SortKey>('winRate');
  const [sortDir, setSortDir] = useState<'desc' | 'asc'>('desc');
  const [expandedHeroId, setExpandedHeroId] = useState<number | null>(null);

  // Map Matrix & Chip sub-filters
  const [mapMetricMode, setMapMetricMode] = useState<'matches' | 'total'>('matches');
  const [mapSort, setMapSort] = useState<MapMatrixSort>('total');
  const [chipQualityFilter, setChipQualityFilter] = useState<string>('all');
  const [chipTagFilter, setChipTagFilter] = useState<string>('all');
  const [synSort, setSynSort] = useState<'matches' | 'winRate'>('matches');

  const cacheKey = statsKey(slot, mode, days, arenaId, difficulty, month);
  const [data, setData] = useState<MatchStatsPayload | null>(() => statsCache.get(cacheKey) || null);
  const [loading, setLoading] = useState<boolean>(() => !statsCache.has(cacheKey));
  const [refreshing, setRefreshing] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);
  const [exportingImage, setExportingImage] = useState<boolean>(false);
  const [exportNotice, setExportNotice] = useState<string | null>(null);

  // Sync URL query params quietly
  useEffect(() => {
    const next = new URLSearchParams();
    if (difficulty !== 'all') next.set('difficulty', difficulty);
    if (month) next.set('month', month);
    else if (days !== 0) next.set('days', String(days));
    if (slot !== 'all') next.set('slot', slot);
    if (mode !== 'all') next.set('mode', mode);
    if (arenaId !== 0) next.set('map', String(arenaId));
    if (viewTab !== 'heroes') next.set('tab', viewTab);
    setSearchParams(next, { replace: true });
  }, [slot, mode, difficulty, month, days, arenaId, viewTab, setSearchParams]);

  const latestStatsKey = useRef(cacheKey);

  const fetchStats = useCallback(
    async (forceRefresh = false) => {
      const key = statsKey(slot, mode, days, arenaId, difficulty, month);
      latestStatsKey.current = key;
      const cached = !forceRefresh ? statsCache.get(key) : undefined;
      if (cached) {
        setData(cached);
        setLoading(false);
        setError(null);
      } else if (!data) {
        setLoading(true);
      } else {
        setRefreshing(true);
      }

      try {
        const payload = await requestStats(slot, mode, days, arenaId, difficulty, month, forceRefresh);
        if (latestStatsKey.current !== key) return;
        setData(payload);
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
    [slot, mode, days, arenaId, difficulty, month],
  );

  useEffect(() => {
    void fetchStats(false);
  }, [fetchStats]);

  // Helper actions for coordinated filter transitions
  const selectDifficulty = useCallback((nextDiff: DifficultyKey) => {
    setDifficulty(nextDiff);
    if (nextDiff !== 'all' && mode === 'pvp') {
      setMode('coop');
    }
  }, [mode]);

  const selectMonth = useCallback((nextMonth: string) => {
    setMonth(nextMonth);
    setDays(0);
  }, []);

  const selectRollingDays = useCallback((nextDays: number) => {
    setMonth('');
    setDays(nextDays);
  }, []);

  const drillIntoMapDifficulty = useCallback((targetArenaId: number, targetDiff: DifficultyKey) => {
    setArenaId(targetArenaId);
    setDifficulty(targetDiff);
    if (targetDiff !== 'all' && mode === 'pvp') {
      setMode('coop');
    }
    setViewTab('heroes');
  }, [mode]);

  // Derived metadata
  const ov = data?.overview;
  const officialAllTime = ov?.officialAllTime;
  const activeDiffMeta = DIFFICULTY_MAP[difficulty] || DIFFICULTY_MAP.all;
  const slotMeta = SLOT_OPTIONS.find((o) => o.key === slot) || SLOT_OPTIONS[0];
  const currentMonthStr = officialAllTime?.currentMonth || currentShanghaiMonth();
  const previousMonthStr = prevMonthKey(currentMonthStr);
  const availableMonths = data?.availableMonths || [];
  const currentMonthEntry = availableMonths.find((m) => m.month === currentMonthStr);
  const prevMonthEntry = availableMonths.find((m) => m.month === previousMonthStr);
  const selectedMonthEntry = month ? availableMonths.find((m) => m.month === month) || null : null;

  const periodShortLabel = useMemo(() => {
    if (month) {
      return selectedMonthEntry?.label || data?.filters?.monthLabel || formatMonthLabel(month);
    }
    if (days > 0) return `近 ${days} 天`;
    return '全部时期';
  }, [month, selectedMonthEntry, data?.filters?.monthLabel, days]);

  const periodRangeText = useMemo(() => {
    if (month) {
      const s = data?.filters?.startDate || selectedMonthEntry?.startDate || `${month}-01`;
      const e = data?.filters?.endDate || selectedMonthEntry?.endDate || '';
      return e ? `${s} ~ ${e}` : s;
    }
    if (ov?.earliestMatchAt && ov?.latestMatchAt) {
      return `${fmtDateShort(ov.earliestMatchAt)} ~ ${fmtDateShort(ov.latestMatchAt)}`;
    }
    return '';
  }, [month, data?.filters?.startDate, data?.filters?.endDate, selectedMonthEntry, ov?.earliestMatchAt, ov?.latestMatchAt]);

  // Map dropdown options sourced directly from unfiltered mapDifficultyMatrix
  const mapMatrix = useMemo(() => {
    return data?.mapDifficultyMatrix || data?.maps || [];
  }, [data]);

  const selectableMaps = useMemo(() => {
    return mapMatrix
      .map((m) => {
        const countForDiff =
          difficulty === 'all'
            ? m.matchCount
            : m.difficultyBreakdown?.[difficulty] ?? m.matchCount;
        return { ...m, countForDiff };
      })
      .filter((m) => m.matchCount > 0)
      .sort((a, b) => b.countForDiff - a.countForDiff || b.matchCount - a.matchCount);
  }, [mapMatrix, difficulty]);

  const selectedMap = selectableMaps.find((m) => m.arenaId === arenaId) ?? null;

  useEffect(() => {
    if (arenaId !== 0 && data && selectableMaps.length > 0 && !selectedMap) {
      setArenaId(0);
    }
  }, [arenaId, data, selectableMaps.length, selectedMap]);

  // Sorted Map × Difficulty Matrix
  const sortedMapMatrix = useMemo(() => {
    const getCellCount = (m: MapStatRow, key: ConcreteDifficultyKey) => {
      if (mapMetricMode === 'total') {
        const det = m.difficultyDetails?.find((d) => d.key === key);
        return det ? det.totalCount : m.difficultyBreakdown?.[key] || 0;
      }
      return m.difficultyBreakdown?.[key] || 0;
    };
    const getRowTotal = (m: MapStatRow) => (mapMetricMode === 'total' ? m.totalCount : m.matchCount);

    return [...mapMatrix]
      .filter((m) => getRowTotal(m) > 0)
      .sort((a, b) => {
        if (mapSort === 'winRate') {
          return (b.winRate ?? -1) - (a.winRate ?? -1) || getRowTotal(b) - getRowTotal(a);
        }
        if (mapSort !== 'total') {
          const diffDelta = getCellCount(b, mapSort) - getCellCount(a, mapSort);
          if (diffDelta !== 0) return diffDelta;
        }
        return getRowTotal(b) - getRowTotal(a) || a.arenaId - b.arenaId;
      });
  }, [mapMatrix, mapMetricMode, mapSort]);

  const mapMatrixTotals = useMemo(() => {
    const perDiff: Record<ConcreteDifficultyKey, number> = {
      extreme: 0,
      crazy: 0,
      nightmare: 0,
      hard: 0,
      normal: 0,
      unknown: 0,
    };
    let matches = 0;
    let rooms = 0;
    let total = 0;
    for (const m of sortedMapMatrix) {
      matches += m.matchCount;
      rooms += m.roomCount;
      total += m.totalCount;
      for (const d of CONCRETE_DIFFICULTIES) {
        if (mapMetricMode === 'total') {
          const det = m.difficultyDetails?.find((x) => x.key === d.key);
          perDiff[d.key] += det ? det.totalCount : m.difficultyBreakdown?.[d.key] || 0;
        } else {
          perDiff[d.key] += m.difficultyBreakdown?.[d.key] || 0;
        }
      }
    }
    return { matches, rooms, total, perDiff };
  }, [sortedMapMatrix, mapMetricMode]);

  const difficultySummary = useMemo<DifficultySummaryRow[]>(() => {
    if (ov?.difficultySummary && ov.difficultySummary.length > 0) {
      return ov.difficultySummary;
    }
    const raw = ov?.difficultyBreakdown;
    const sumAll = raw ? CONCRETE_DIFFICULTIES.reduce((s, d) => s + (raw[d.key] || 0), 0) : 0;
    return CONCRETE_DIFFICULTIES.map((d) => {
      const cnt = raw?.[d.key] || 0;
      return {
        key: d.key,
        difficulty: d.id ?? -1,
        label: d.label,
        short: d.short,
        matches: cnt,
        picks: 0,
        shareRate: sumAll > 0 ? Number(((cnt * 100) / sumAll).toFixed(1)) : 0,
        winRate: null,
        giveUpRate: null,
        deepSamples: 0,
        avgTurns: null,
        avgDeaths: null,
        avgDamage: null,
        liveRooms: 0,
      };
    });
  }, [ov?.difficultySummary, ov?.difficultyBreakdown]);

  const totalCoopDifficultyMatches = useMemo(
    () => difficultySummary.reduce((s, d) => s + d.matches, 0),
    [difficultySummary],
  );

  // Hero filtering & sorting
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

  const allSortedHeroes = useMemo(() => (data ? sortHeroes(data.heroes) : []), [data, sortHeroes]);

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

  const handleExportAllHeroesImage = useCallback(async () => {
    if (!isAdmin || !data || exportingImage) return;
    setExportingImage(true);
    setExportNotice(null);
    try {
      const baseModeLabel = mode === 'coop' ? '合作挑战' : mode === 'pvp' ? '标准 PVP' : '全部模式';
      const modeLabel = arenaId !== 0 ? `${baseModeLabel} · ${selectedMap?.name ?? `地图 #${arenaId}`}` : baseModeLabel;
      const diffTitlePrefix = difficulty === 'all' ? '' : `${activeDiffMeta.label}难度 · `;
      const periodTitlePrefix = month ? `${periodShortLabel} · ` : '';
      await exportHeroRankingPosterPng({
        title: `${periodTitlePrefix}${diffTitlePrefix}${slotMeta.heading}`,
        difficultyLabel: difficulty === 'all' ? '全难度' : `${activeDiffMeta.label}难度`,
        slotLabel: slotMeta.label,
        modeLabel,
        daysLabel: periodShortLabel,
        sortLabel: SORT_LABELS[sortKey],
        sortDirLabel: sortDir === 'asc' ? '升序' : '降序',
        dateSpan: periodRangeText,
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
  }, [
    isAdmin,
    data,
    exportingImage,
    mode,
    arenaId,
    selectedMap,
    difficulty,
    activeDiffMeta.label,
    month,
    periodShortLabel,
    periodRangeText,
    slotMeta,
    sortKey,
    sortDir,
    theme,
    allSortedHeroes,
  ]);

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

  const allTimeSpan =
    officialAllTime?.allTimeEarliestMatchAt && officialAllTime?.allTimeLatestMatchAt
      ? `${fmtDateShort(officialAllTime.allTimeEarliestMatchAt)} ~ ${fmtDateShort(officialAllTime.allTimeLatestMatchAt)}`
      : ov?.earliestMatchAt && ov?.latestMatchAt
        ? `${fmtDateShort(ov.earliestMatchAt)} ~ ${fmtDateShort(ov.latestMatchAt)}`
        : '';

  const heroHeading = `${month ? `${periodShortLabel} · ` : ''}${
    difficulty !== 'all' ? `${activeDiffMeta.label}难度 · ` : ''
  }${slotMeta.heading}`;

  return (
    <div className="gs-page">
      {/* Editorial Header */}
      <header className="gs-head">
        <div className="gs-head-title-wrap">
          <div className="gs-eyebrow">
            <span className="gs-eyebrow-dot" />
            <span>XINGSHU BOT TELEMETRY · 分难度与自然月全库统计</span>
          </div>
          <h1>《吉星派对》全库角色与对局数据统计</h1>
          <p className="gs-head-desc">
            对齐星枢 QQ Bot 五难度（极限 / 疯狂 / 噩梦 / 困难 / 普通）精确统计与自然月度切分（UTC+8 1 日至月底），同步完整保留官方全量生涯累计数据，支持精细查看各张地图的场次与难度分布（已剔除人机 AI 与重复录像，零个人隐私暴露）。
          </p>
        </div>

        <div className="gs-head-meta">
          {allTimeSpan && (
            <span className="gs-meta-chip" title="全库历史对局收录跨度">
              <Database size={13} />
              <span>全库覆盖 {allTimeSpan}</span>
            </span>
          )}
          {isAdmin && data && (
            <button
              type="button"
              className={`gs-export-btn ${exportNotice ? 'is-done' : ''}`}
              onClick={() => void handleExportAllHeroesImage()}
              disabled={loading || exportingImage || allSortedHeroes.length === 0}
              title={`仅管理员可见 · 按当前难度、时期、号位与排序导出全部 ${allSortedHeroes.length} 名角色高清 PNG 排行长图`}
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

      {/* 5-Card Dual-Track KPI Telemetry Strip */}
      {ov && (
        <section className="gs-kpi-grid" aria-label="核心统计概览">
          <div className="gs-kpi-card">
            <div className="gs-kpi-label">
              <span>当前口径去重对局</span>
              <Trophy size={14} />
            </div>
            <div className="gs-kpi-val">{fmtInt(ov.uniqueMatches)}</div>
            <div className="gs-kpi-sub" title={`${periodShortLabel} · ${activeDiffMeta.label} · 深度结算 ${fmtInt(ov.deepSampleMatches)} 场`}>
              {periodShortLabel} · {activeDiffMeta.label} · 深度 {fmtInt(ov.deepSampleMatches)} 场
            </div>
          </div>

          <div className="gs-kpi-card">
            <div className="gs-kpi-label">
              <span>当前筛选出场人次</span>
              <Users size={14} />
            </div>
            <div className="gs-kpi-val">{fmtInt(ov.totalPicks)}</div>
            <div className="gs-kpi-sub">
              全库追踪 {fmtInt(ov.uniqueTrackedUids)} 独立玩家 · 已剔除 AI
            </div>
          </div>

          <div className="gs-kpi-card is-official">
            <div className="gs-kpi-label">
              <span>官方全量生涯总场次</span>
              <span className="gs-official-tag">
                <Flame size={11} />
                <span>官方全量</span>
              </span>
            </div>
            <div className="gs-kpi-val">{fmtInt(officialAllTime?.totalCareerFights ?? ov.totalCareerFights)}</div>
            <div
              className="gs-kpi-sub"
              title="无论怎么切换月份或难度，始终完整保留官方全量生涯与全库累计统计"
            >
              {fmtInt(ov.syncedAccountsCount)} 同步号 + {fmtInt(Math.max(0, ov.uniqueTrackedUids - ov.syncedAccountsCount))} 已录 · 全库 {fmtInt(officialAllTime?.allTimeUniqueMatches ?? ov.uniqueMatches)} 局
            </div>
          </div>

          <div className="gs-kpi-card">
            <div className="gs-kpi-label">
              <span>当前口径综合胜率</span>
              <BarChart3 size={14} />
            </div>
            <div className="gs-kpi-val is-good">{fmtPct(ov.overallWinRate, 1)}</div>
            <div className="gs-kpi-sub">
              拔线率 {fmtPct(ov.overallGiveUpRate, 2)} · 均轮 {fmtNum(ov.avgTurns, 2)}
            </div>
          </div>

          <div className="gs-kpi-card">
            <div className="gs-kpi-label">
              <span>实时观测与地图覆盖</span>
              <Activity size={14} />
            </div>
            <div className="gs-kpi-val">{fmtInt(ov.liveRoomsCount)}</div>
            <div className="gs-kpi-sub">
              {fmtInt(ov.livePlayerSnapshots)} 人次面板 · 覆盖 {mapMatrix.length} 张地图
            </div>
          </div>
        </section>
      )}

      {/* Unified 3-Tier Scope & Filter Console */}
      <section className="gs-controls" aria-label="难度、自然月与维度筛选栏">
        {/* Tier 1: Difficulty Pills + Calendar Month / Period Switcher */}
        <div className="gs-control-row">
          <div className="gs-diff-strip" role="tablist" aria-label="场次难度筛选">
            <span className="gs-control-group-label">难度</span>
            {DIFFICULTY_OPTIONS.map((opt) => {
              const count =
                opt.key === 'all'
                  ? ov
                    ? ov.modeBreakdown.coop + ov.modeBreakdown.pvp + ov.modeBreakdown.other
                    : null
                  : ov?.difficultyBreakdown?.[opt.key] ?? null;
              return (
                <button
                  key={opt.key}
                  type="button"
                  role="tab"
                  aria-selected={difficulty === opt.key}
                  className={`gs-diff-pill diff-${opt.key} ${difficulty === opt.key ? 'is-active' : ''}`}
                  onClick={() => selectDifficulty(opt.key)}
                >
                  <span className="gs-diff-dot" style={{ background: opt.cssVar }} />
                  <span>{opt.label}</span>
                  {count !== null && <span className="gs-seg-count">{fmtInt(count)}</span>}
                </button>
              );
            })}
          </div>

          <div className="gs-period-bar" aria-label="统计时期与自然月筛选">
            <div className="gs-seg-group" role="tablist" aria-label="快捷时间切换">
              <button
                type="button"
                role="tab"
                aria-selected={!month && days === 0}
                className={`gs-seg-btn ${!month && days === 0 ? 'is-active' : ''}`}
                onClick={() => selectRollingDays(0)}
              >
                <span>全部时期</span>
              </button>
              <button
                type="button"
                role="tab"
                aria-selected={month === currentMonthStr}
                className={`gs-seg-btn ${month === currentMonthStr ? 'is-active' : ''}`}
                onClick={() => selectMonth(currentMonthStr)}
                title={`自然月统计：${currentMonthEntry?.startDate || `${currentMonthStr}-01`} 至 ${currentMonthEntry?.endDate || '月底'} (UTC+8)`}
              >
                <Calendar size={12} />
                <span>本月 ({Number(currentMonthStr.slice(5))}月)</span>
                {currentMonthEntry && <span className="gs-seg-count">{fmtInt(currentMonthEntry.matches)}</span>}
              </button>
              {prevMonthEntry && (
                <button
                  type="button"
                  role="tab"
                  aria-selected={month === previousMonthStr}
                  className={`gs-seg-btn ${month === previousMonthStr ? 'is-active' : ''}`}
                  onClick={() => selectMonth(previousMonthStr)}
                  title={`自然月统计：${prevMonthEntry.startDate} 至 ${prevMonthEntry.endDate} (UTC+8)`}
                >
                  <span>上月 ({Number(previousMonthStr.slice(5))}月)</span>
                  <span className="gs-seg-count">{fmtInt(prevMonthEntry.matches)}</span>
                </button>
              )}
              <button
                type="button"
                role="tab"
                aria-selected={!month && days === 30}
                className={`gs-seg-btn ${!month && days === 30 ? 'is-active' : ''}`}
                onClick={() => selectRollingDays(30)}
              >
                <span>近 30 天</span>
              </button>
              <button
                type="button"
                role="tab"
                aria-selected={!month && days === 7}
                className={`gs-seg-btn ${!month && days === 7 ? 'is-active' : ''}`}
                onClick={() => selectRollingDays(7)}
              >
                <span>近 7 天</span>
              </button>
            </div>

            {availableMonths.length > 0 && (
              <select
                className="gs-select gs-month-select"
                aria-label="按自然月选择"
                value={month}
                onChange={(e) => {
                  const val = e.target.value;
                  if (val) selectMonth(val);
                  else selectRollingDays(0);
                }}
              >
                <option value="">按历史自然月切换…</option>
                {availableMonths.map((m) => (
                  <option key={m.month} value={m.month}>
                    {m.label}{m.isCurrent ? ' (本月)' : ''} · {fmtInt(m.matches)} 局
                  </option>
                ))}
              </select>
            )}
          </div>
        </div>

        <div className="gs-control-divider" />

        {/* Tier 2: Slot Segmented Control + Mode / Map / Min Samples / Search */}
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
              onChange={(e) => {
                const nextMode = e.target.value as ModeKey;
                setMode(nextMode);
                if (nextMode === 'pvp' && difficulty !== 'all') {
                  setDifficulty('all');
                }
              }}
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
              aria-label="地图筛选"
              value={arenaId}
              onChange={(e) => setArenaId(Number(e.target.value))}
              disabled={selectableMaps.length === 0 && arenaId === 0}
            >
              <option value={0}>全部地图 ({selectableMaps.length})</option>
              {arenaId !== 0 && !selectedMap && <option value={arenaId}>地图 #{arenaId}</option>}
              {selectableMaps.map((m) => (
                <option key={m.arenaId} value={m.arenaId}>
                  {m.name} ({fmtInt(m.countForDiff)})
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

        {/* Active Context Scope Banners */}
        {(month || difficulty !== 'all' || arenaId !== 0) && (
          <div className="gs-scope-banners">
            {month && (
              <div className="gs-scope-banner is-month" role="status">
                <Calendar size={14} />
                <span className="gs-scope-banner-text">
                  当前为自然月精细统计：<strong>{periodShortLabel}</strong>（{periodRangeText}，中国时间 UTC+8）
                  {ov && <> · 当前口径收录 <strong>{fmtInt(ov.uniqueMatches)}</strong> 局</>}。官方全量生涯总场次始终保留全库统计。
                </span>
                <div className="gs-scope-actions">
                  {viewTab !== 'maps' && (
                    <button
                      type="button"
                      className="gs-map-scope-clear"
                      onClick={() => setViewTab('maps')}
                    >
                      看本月地图×难度分布
                    </button>
                  )}
                  <button
                    type="button"
                    className="gs-map-scope-clear"
                    onClick={() => selectRollingDays(0)}
                  >
                    切回全部时期
                  </button>
                </div>
              </div>
            )}

            {difficulty !== 'all' && (
              <div className="gs-scope-banner is-diff" role="status">
                <span className="gs-diff-dot" style={{ background: activeDiffMeta.cssVar }} />
                <span className="gs-scope-banner-text">
                  当前已筛选 <strong>{activeDiffMeta.label}难度</strong>（仅统计合作挑战对应难度的云端去重对局；角色表最右列「官方生涯总场」仍保留全量官方累计口径）。
                </span>
                <div className="gs-scope-actions">
                  <button
                    type="button"
                    className="gs-map-scope-clear"
                    onClick={() => selectDifficulty('all')}
                  >
                    切回全难度
                  </button>
                </div>
              </div>
            )}

            {arenaId !== 0 && (
              <div className="gs-map-scope" role="status">
                <MapPin size={14} />
                <span>
                  当前只统计「{selectedMap?.name ?? `地图 #${arenaId}`}」
                  {ov && <>：{fmtInt(ov.uniqueMatches)} 局</>}。只有已解析回放的对局才知道地图，所以这里的数据只来自带地图元数据的对局。
                  {ov && ov.uniqueMatches < SMALL_MAP_SAMPLE && (
                    <strong className="gs-map-scope-warn"> 样本较少，结果仅供参考。</strong>
                  )}
                </span>
                <button type="button" className="gs-map-scope-clear" onClick={() => setArenaId(0)}>
                  查看全部地图
                </button>
              </div>
            )}
          </div>
        )}
      </section>

      {/* Primary 5-Tab Switcher */}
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
            className={`gs-view-tab ${viewTab === 'overview' ? 'is-active' : ''}`}
            onClick={() => setViewTab('overview')}
          >
            <BarChart3 size={14} />
            <span>难度与月度总览</span>
          </button>
          <button
            type="button"
            className={`gs-view-tab ${viewTab === 'maps' ? 'is-active' : ''}`}
            onClick={() => setViewTab('maps')}
          >
            <MapPin size={14} />
            <span>地图×难度分布</span>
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
            className={`gs-view-tab ${viewTab === 'synergy' ? 'is-active' : ''}`}
            onClick={() => setViewTab('synergy')}
          >
            <Sparkles size={14} />
            <span>组合搭配与趋势</span>
          </button>
        </div>

        {ov && (
          <div className="gs-panel-badge">
            当前均值：胜率 {fmtPct(ov.overallWinRate)} · 轮次 {fmtNum(ov.avgTurns, 2)} · 倒地{' '}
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

      {/* ═══════════════════════════════════════════════════════════════════════
          TAB 1: Character Detailed Leaderboard (Flagship Table + 2x2 Drawer)
         ═══════════════════════════════════════════════════════════════════════ */}
      {data && viewTab === 'heroes' && (
        <section className="gs-panel" aria-label="角色深度排行表">
          <div className="gs-panel-head">
            <h2 className="gs-panel-title">
              <span>{heroHeading}</span>
              <span className={`gs-diff-badge diff-${difficulty}`}>
                <span className="gs-diff-dot" style={{ background: activeDiffMeta.cssVar }} />
                <span>{activeDiffMeta.label}</span>
              </span>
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
                  <th className="is-left" style={{ minWidth: 168 }}>角色（点击展开分难度明细）</th>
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
                  <th title="始终保留全库官方全量生涯累计出场总场次（不因月份或难度筛选归零）">
                    <button
                      type="button"
                      className={`gs-sort-btn ${sortKey === 'careerFights' ? 'is-active' : ''}`}
                      onClick={() => handleSort('careerFights')}
                    >
                      <span>官方生涯总场</span>
                      {renderSortIcon('careerFights')}
                    </button>
                  </th>
                </tr>
              </thead>
              <tbody>
                {filteredHeroes.length === 0 ? (
                  <tr>
                    <td colSpan={13} className="gs-empty-box">
                      当前筛选条件下没有匹配的角色，可尝试切回「全难度 / 全部时期」或清空搜索词。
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
                    const heroDiffRows = h.difficultyStats || [];

                    return (
                      <React.Fragment key={h.heroId}>
                        <tr
                          className={`gs-hero-row ${expanded ? 'is-expanded' : ''}`}
                          onClick={() => setExpandedHeroId(expanded ? null : h.heroId)}
                        >
                          <td className="is-center">
                            <span className={`gs-rank-num ${rank <= 3 ? `is-top${rank}` : ''}`}>{rank}</span>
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

                        {/* Upgraded 2x2 Inline Hero Deep Detail Drawer */}
                        {expanded && (
                          <tr className="gs-detail-row">
                            <td colSpan={13}>
                              <div className="gs-detail-drawer-v2">
                                {/* Box 1: Per-Difficulty Breakdown */}
                                <div className="gs-detail-box">
                                  <h4>
                                    <span>分场次难度战绩（{periodShortLabel}）</span>
                                    <span>点击难度可一键切换筛选</span>
                                  </h4>
                                  <div className="gs-hero-diff-list">
                                    {heroDiffRows.map((ds) => {
                                      const dm = DIFFICULTY_MAP[ds.key];
                                      return (
                                        <button
                                          key={ds.key}
                                          type="button"
                                          className={`gs-hero-diff-row ${difficulty === ds.key ? 'is-active' : ''}`}
                                          onClick={(e) => {
                                            e.stopPropagation();
                                            selectDifficulty(ds.key);
                                          }}
                                        >
                                          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 5, fontWeight: 700 }}>
                                            <span className="gs-diff-dot" style={{ background: dm.cssVar }} />
                                            <span>{ds.label}</span>
                                          </span>
                                          <div className="gs-rate-track">
                                            <div
                                              className="gs-rate-fill"
                                              style={{
                                                width: `${Math.min(100, ds.share).toFixed(1)}%`,
                                                background: dm.cssVar,
                                              }}
                                            />
                                          </div>
                                          <span className="gs-muted" style={{ textAlign: 'right' }}>
                                            {fmtPct(ds.share, 0)}
                                          </span>
                                          <strong
                                            className={`gs-win-text ${winRateTone(ds.winRate)}`}
                                            style={{ textAlign: 'right' }}
                                          >
                                            {fmtPct(ds.winRate, 1)}
                                          </strong>
                                          <span className="gs-muted" style={{ textAlign: 'right' }}>
                                            {fmtInt(ds.picks)}次
                                          </span>
                                          <span className="gs-muted" style={{ textAlign: 'right' }}>
                                            {ds.avgTurns !== null ? `${fmtNum(ds.avgTurns, 1)}轮` : '—'}
                                          </span>
                                        </button>
                                      );
                                    })}
                                  </div>
                                </div>

                                {/* Box 2: 4-Slot Distribution + Preserved Official All-Time Career */}
                                <div className="gs-detail-box">
                                  <h4>
                                    <span>四号位分布 & 官方全量生涯档案</span>
                                    <span>全号位 {fmtInt(h.slotStats.reduce((s, x) => s + x.picks, 0))} 人次</span>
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
                                      <span>官方生涯总场 ({fmtPct(h.career.shareRate, 1)})</span>
                                      <strong>{fmtInt(h.career.fightCount)}</strong>
                                    </div>
                                    <div className="gs-mini-metric">
                                      <span>全库拥有率 / 终突率</span>
                                      <strong>
                                        {fmtPct(h.career.ownedRate, 1)} / {fmtPct(h.career.breakthroughRate, 1)}
                                      </strong>
                                    </div>
                                    <div className="gs-mini-metric">
                                      <span>均合作等级</span>
                                      <strong>Lv.{fmtNum(h.career.avgPveLevel, 1)}</strong>
                                    </div>
                                  </div>
                                </div>

                                {/* Box 3: Deep Combat & Live Panel Metrics */}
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

                                {/* Box 4: Hero Top Chips */}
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

      {/* ═══════════════════════════════════════════════════════════════════════
          TAB 2: Difficulty & Monthly Overview (NEW Flagship View)
         ═══════════════════════════════════════════════════════════════════════ */}
      {data && viewTab === 'overview' && (
        <div className="gs-stack-section">
          {/* A. 5-Difficulty Distribution Breakdown + Cards */}
          <section className="gs-panel" aria-label="分场次难度全维度总览">
            <div className="gs-panel-head">
              <h2 className="gs-panel-title">
                <BarChart3 size={16} />
                <span>分场次难度结构总览（{periodShortLabel}）</span>
              </h2>
              <span className="gs-panel-badge">
                合作挑战共 {fmtInt(totalCoopDifficultyMatches)} 局 · 点击任意难度卡直达对应角色榜
              </span>
            </div>

            <div className="gs-diff-stacked-wrap">
              {/* Proportional Stacked Bar */}
              <div className="gs-stacked-bar-lg" aria-label="难度占比条">
                {difficultySummary.map((row) => {
                  if (row.matches <= 0 || totalCoopDifficultyMatches <= 0) return null;
                  const meta = DIFFICULTY_MAP[row.key];
                  const pct = (row.matches / totalCoopDifficultyMatches) * 100;
                  return (
                    <div
                      key={row.key}
                      className="gs-stacked-seg"
                      style={{ width: `${pct.toFixed(2)}%`, background: meta.cssVar }}
                      title={`${row.label}：${fmtInt(row.matches)} 局 (${fmtPct(row.shareRate, 1)})`}
                      onClick={() => {
                        selectDifficulty(row.key);
                        setViewTab('heroes');
                      }}
                    />
                  );
                })}
              </div>

              <div className="gs-diff-legend">
                {difficultySummary.map((row) => {
                  const meta = DIFFICULTY_MAP[row.key];
                  return (
                    <span key={row.key} className="gs-diff-legend-item">
                      <span className="gs-diff-dot" style={{ background: meta.cssVar }} />
                      <strong>{row.label}</strong>
                      <span className="gs-muted">
                        {fmtInt(row.matches)} 局 ({fmtPct(row.shareRate, 1)})
                      </span>
                    </span>
                  );
                })}
              </div>

              {/* 6 Difficulty Cards */}
              <div className="gs-diff-cards-grid">
                {difficultySummary.map((row) => {
                  const meta = DIFFICULTY_MAP[row.key];
                  const isSel = difficulty === row.key;
                  return (
                    <button
                      key={row.key}
                      type="button"
                      className={`gs-diff-card ${isSel ? 'is-selected' : ''}`}
                      onClick={() => {
                        selectDifficulty(row.key);
                        setViewTab('heroes');
                      }}
                    >
                      <div className="gs-diff-card-head">
                        <span className={`gs-diff-badge diff-${row.key}`}>
                          <span className="gs-diff-dot" style={{ background: meta.cssVar }} />
                          <span>{row.label}难度</span>
                        </span>
                        <span className="gs-muted" style={{ fontSize: 11.5 }}>
                          实时观测 {fmtInt(row.liveRooms)} 局
                        </span>
                      </div>

                      <div className="gs-diff-card-main">
                        <span className="gs-diff-card-count">
                          {fmtInt(row.matches)}{' '}
                          <span style={{ fontSize: 12.5, fontWeight: 600 }} className="gs-muted">
                            局
                          </span>
                        </span>
                        <span className="gs-diff-card-share" style={{ color: meta.cssVar }}>
                          占 {fmtPct(row.shareRate, 1)}
                        </span>
                      </div>

                      <div className="gs-diff-card-metrics">
                        <div className="gs-diff-card-metric">
                          <span>胜率</span>
                          <strong className={`gs-win-text ${winRateTone(row.winRate)}`}>
                            {fmtPct(row.winRate, 1)}
                          </strong>
                        </div>
                        <div className="gs-diff-card-metric">
                          <span>拔线率</span>
                          <strong>{fmtPct(row.giveUpRate, 2)}</strong>
                        </div>
                        <div className="gs-diff-card-metric">
                          <span>均轮次</span>
                          <strong>{fmtNum(row.avgTurns, 2)}</strong>
                        </div>
                        <div className="gs-diff-card-metric">
                          <span>均伤害</span>
                          <strong>{fmtNum(row.avgDamage, 1)}</strong>
                        </div>
                      </div>
                    </button>
                  );
                })}
              </div>
            </div>
          </section>

          {/* B. Daily Difficulty-Stacked Chart (Calendar Full Month 01..31 or Recent 30 Days) */}
          <StackedDailyTrendChart
            points={data.dailyTrend}
            isMonthMode={Boolean(month)}
            activeDifficulty={difficulty}
            title={
              month
                ? `${periodShortLabel} 逐日场次与难度分布（${periodRangeText}）`
                : '近 30 个活跃日采集与难度堆叠趋势'
            }
            badgeText={
              month
                ? `全月 ${data.dailyTrend.length} 个自然日 · 中国时间 UTC+8`
                : '悬停或点击柱条查看当日各难度明细'
            }
          />

          {/* C. Monthly History & Difficulty Evolution Table */}
          <section className="gs-panel" aria-label="历月自然月统计总表">
            <div className="gs-panel-head">
              <h2 className="gs-panel-title">
                <Calendar size={16} />
                <span>自然月度统计与难度演变表</span>
              </h2>
              <span className="gs-panel-badge">
                共 {availableMonths.length} 个自然月 · 点击「查看该月」切入全月精细统计与地图分布
              </span>
            </div>

            <div className="gs-table-scroll">
              <table className="gs-matrix-table" style={{ minWidth: 980 }}>
                <thead>
                  <tr>
                    <th className="is-left">月份（UTC+8 起止日）</th>
                    <th>总场次</th>
                    <th className="is-left">难度构成</th>
                    {CONCRETE_DIFFICULTIES.map((d) => (
                      <th key={d.key}>
                        <span style={{ display: 'inline-flex', alignItems: 'center', gap: 4 }}>
                          <span className="gs-diff-dot" style={{ background: d.cssVar }} />
                          <span>{d.label}</span>
                        </span>
                      </th>
                    ))}
                    <th>胜率</th>
                    <th>拔线率</th>
                    <th className="is-center">操作</th>
                  </tr>
                </thead>
                <tbody>
                  {availableMonths.length === 0 ? (
                    <tr>
                      <td colSpan={12} className="gs-empty-box">暂无按月归档的对局数据。</td>
                    </tr>
                  ) : (
                    availableMonths.map((m) => {
                      const isCurSel = month === m.month;
                      const diffSum = CONCRETE_DIFFICULTIES.reduce(
                        (s, d) => s + (m.difficultyBreakdown?.[d.key] || 0),
                        0,
                      );
                      return (
                        <tr key={m.month} className={isCurSel ? 'is-focused-map' : ''}>
                          <td className="is-left">
                            <div className="gs-map-cell-title">
                              <div className="gs-map-cell-name-row">
                                <span className="gs-map-cell-name">{m.label}</span>
                                {m.isCurrent && <span className="gs-official-tag">本月</span>}
                              </div>
                              <span className="gs-map-cell-sub">
                                {m.startDate} ~ {m.endDate}（{m.daysInMonth} 天）
                              </span>
                            </div>
                          </td>
                          <td>
                            <strong>{fmtInt(m.matches)}</strong>
                          </td>
                          <td className="is-left">
                            <div className="gs-stacked-bar-sm">
                              {diffSum > 0 &&
                                CONCRETE_DIFFICULTIES.map((d) => {
                                  const cnt = m.difficultyBreakdown?.[d.key] || 0;
                                  if (cnt <= 0) return null;
                                  return (
                                    <div
                                      key={d.key}
                                      style={{
                                        width: `${((cnt / diffSum) * 100).toFixed(2)}%`,
                                        background: d.cssVar,
                                      }}
                                      title={`${d.label}：${fmtInt(cnt)} 局`}
                                    />
                                  );
                                })}
                            </div>
                          </td>
                          {CONCRETE_DIFFICULTIES.map((d) => {
                            const cnt = m.difficultyBreakdown?.[d.key] || 0;
                            return (
                              <td key={d.key} className={cnt === 0 ? 'gs-muted' : ''}>
                                {cnt > 0 ? fmtInt(cnt) : '—'}
                              </td>
                            );
                          })}
                          <td>
                            <span className={`gs-win-text ${winRateTone(m.winRate)}`}>
                              {fmtPct(m.winRate, 1)}
                            </span>
                          </td>
                          <td className="gs-muted">{fmtPct(m.giveUpRate, 2)}</td>
                          <td className="is-center">
                            <button
                              type="button"
                              className={`gs-month-action-btn ${isCurSel ? 'is-active' : ''}`}
                              onClick={() => {
                                if (isCurSel) {
                                  setViewTab('maps');
                                } else {
                                  selectMonth(m.month);
                                }
                              }}
                            >
                              {isCurSel ? '看本月地图' : '切到该月'}
                            </button>
                          </td>
                        </tr>
                      );
                    })
                  )}
                </tbody>
              </table>
            </div>
          </section>
        </div>
      )}

      {/* ═══════════════════════════════════════════════════════════════════════
          TAB 3: Map × 5-Difficulty Distribution Matrix + Hot Chips Meta
         ═══════════════════════════════════════════════════════════════════════ */}
      {data && viewTab === 'maps' && (
        <div className="gs-stack-section">
          {/* Full-width Map × Difficulty Matrix */}
          <section className="gs-panel" aria-label="各张地图场次与五难度分布矩阵">
            <div className="gs-panel-head">
              <h2 className="gs-panel-title">
                <MapPin size={16} />
                <span>各张地图场次与五难度精细分布（{periodShortLabel}）</span>
              </h2>
              <div className="gs-filter-right">
                <div className="gs-seg-group" role="tablist" aria-label="地图统计口径">
                  <button
                    type="button"
                    role="tab"
                    aria-selected={mapMetricMode === 'matches'}
                    className={`gs-seg-btn ${mapMetricMode === 'matches' ? 'is-active' : ''}`}
                    onClick={() => setMapMetricMode('matches')}
                  >
                    去重结算场次
                  </button>
                  <button
                    type="button"
                    role="tab"
                    aria-selected={mapMetricMode === 'total'}
                    className={`gs-seg-btn ${mapMetricMode === 'total' ? 'is-active' : ''}`}
                    onClick={() => setMapMetricMode('total')}
                  >
                    含实时观战总样本
                  </button>
                </div>

                <select
                  className="gs-select"
                  aria-label="地图排序方式"
                  value={mapSort}
                  onChange={(e) => setMapSort(e.target.value as MapMatrixSort)}
                >
                  <option value="total">按总场次排序</option>
                  <option value="crazy">按疯狂难度排序</option>
                  <option value="extreme">按极限难度排序</option>
                  <option value="nightmare">按噩梦难度排序</option>
                  <option value="hard">按困难难度排序</option>
                  <option value="normal">按普通难度排序</option>
                  <option value="winRate">按综合胜率排序</option>
                </select>
              </div>
            </div>

            <div className="gs-table-scroll">
              {sortedMapMatrix.length === 0 ? (
                <div className="gs-empty-box">当前时期范围内暂无带地图 ID 的对局或观战样本。</div>
              ) : (
                <table className="gs-matrix-table">
                  <thead>
                    <tr>
                      <th className="is-left" style={{ minWidth: 185 }}>
                        地图名称（点击任意难度单元格钻取角色榜）
                      </th>
                      <th>{mapMetricMode === 'matches' ? '结算场次 / 占比' : '总样本 / 占比'}</th>
                      <th className="is-left">难度构成</th>
                      {CONCRETE_DIFFICULTIES.map((d) => (
                        <th key={d.key}>
                          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 4 }}>
                            <span className="gs-diff-dot" style={{ background: d.cssVar }} />
                            <span>{d.label}</span>
                          </span>
                        </th>
                      ))}
                      <th>综合胜率 / 均轮</th>
                      <th>常选角色</th>
                    </tr>
                  </thead>
                  <tbody>
                    {sortedMapMatrix.map((m) => {
                      const rowCount = mapMetricMode === 'matches' ? m.matchCount : m.totalCount;
                      const denom = mapMetricMode === 'matches' ? mapMatrixTotals.matches : mapMatrixTotals.total;
                      const rowShare = denom > 0 ? (rowCount * 100) / denom : 0;
                      const detailByKey = new Map(
                        (m.difficultyDetails || []).map((dd) => [dd.key, dd] as const),
                      );
                      const coopDiffSum = CONCRETE_DIFFICULTIES.reduce((s, d) => {
                        const det = detailByKey.get(d.key);
                        const c = mapMetricMode === 'matches' ? det?.matchCount ?? m.difficultyBreakdown?.[d.key] ?? 0 : det?.totalCount ?? 0;
                        return s + c;
                      }, 0);

                      return (
                        <tr key={m.arenaId} className={arenaId === m.arenaId ? 'is-focused-map' : ''}>
                          <td className="is-left">
                            <div className="gs-map-cell-title">
                              <div className="gs-map-cell-name-row">
                                <span className="gs-map-cell-name">{m.name}</span>
                                <span className="gs-muted" style={{ fontSize: 11 }}>
                                  #{m.arenaId}
                                </span>
                              </div>
                              <div className="gs-map-cell-sub">
                                <span>结算 {fmtInt(m.matchCount)}</span>
                                <span>·</span>
                                <span>观战 {fmtInt(m.roomCount)}</span>
                                {m.matchCount > 0 && (
                                  <button
                                    type="button"
                                    className="gs-map-focus-btn"
                                    style={{ marginLeft: 4 }}
                                    onClick={() => drillIntoMapDifficulty(m.arenaId, 'all')}
                                  >
                                    看全难度角色
                                  </button>
                                )}
                              </div>
                            </div>
                          </td>

                          <td>
                            <div style={{ display: 'flex', flexDirection: 'column', alignItems: 'flex-end', gap: 2 }}>
                              <strong>{fmtInt(rowCount)}</strong>
                              <span className="gs-muted" style={{ fontSize: 11 }}>
                                {fmtPct(rowShare, 1)}
                              </span>
                            </div>
                          </td>

                          <td className="is-left">
                            <div className="gs-stacked-bar-sm">
                              {coopDiffSum > 0 &&
                                CONCRETE_DIFFICULTIES.map((d) => {
                                  const det = detailByKey.get(d.key);
                                  const c =
                                    mapMetricMode === 'matches'
                                      ? det?.matchCount ?? m.difficultyBreakdown?.[d.key] ?? 0
                                      : det?.totalCount ?? 0;
                                  if (c <= 0) return null;
                                  return (
                                    <div
                                      key={d.key}
                                      style={{
                                        width: `${((c / coopDiffSum) * 100).toFixed(2)}%`,
                                        background: d.cssVar,
                                      }}
                                      title={`${m.name} · ${d.label}：${fmtInt(c)} 局 (${fmtPct((c * 100) / coopDiffSum, 1)})`}
                                    />
                                  );
                                })}
                            </div>
                          </td>

                          {CONCRETE_DIFFICULTIES.map((d) => {
                            const det = detailByKey.get(d.key);
                            const cellMatches = det?.matchCount ?? m.difficultyBreakdown?.[d.key] ?? 0;
                            const cellVal = mapMetricMode === 'matches' ? cellMatches : det?.totalCount ?? cellMatches;
                            const cellShare = coopDiffSum > 0 ? (cellVal * 100) / coopDiffSum : 0;
                            const isActiveCell = arenaId === m.arenaId && difficulty === d.key;

                            if (cellVal <= 0) {
                              return (
                                <td key={d.key} className="gs-muted">
                                  —
                                </td>
                              );
                            }

                            return (
                              <td key={d.key}>
                                <button
                                  type="button"
                                  className={`gs-diff-cell-btn ${isActiveCell ? 'is-active' : ''}`}
                                  title={`${m.name} · ${d.label}：结算 ${fmtInt(cellMatches)} 局 / 观战 ${fmtInt(det?.roomCount ?? 0)} 局 · 本图占比 ${fmtPct(cellShare, 1)}${det?.winRate !== null && det?.winRate !== undefined ? ` · 胜率 ${fmtPct(det.winRate, 1)}` : ''}${det?.avgTurns !== null && det?.avgTurns !== undefined ? ` · 均轮 ${fmtNum(det.avgTurns, 1)}` : ''}（点击查看角色排行）`}
                                  onClick={() => drillIntoMapDifficulty(m.arenaId, d.key)}
                                >
                                  <span className="gs-diff-cell-count" style={{ color: d.cssVar }}>
                                    {fmtInt(cellVal)}
                                  </span>
                                  <span className="gs-diff-cell-meta">
                                    {det?.winRate !== null && det?.winRate !== undefined
                                      ? `${fmtPct(det.winRate, 1)} · ${fmtPct(cellShare, 0)}`
                                      : fmtPct(cellShare, 1)}
                                  </span>
                                </button>
                              </td>
                            );
                          })}

                          <td>
                            <div style={{ display: 'flex', flexDirection: 'column', alignItems: 'flex-end', gap: 2 }}>
                              <strong className={`gs-win-text ${winRateTone(m.winRate)}`}>
                                {fmtPct(m.winRate, 1)}
                              </strong>
                              <span className="gs-muted" style={{ fontSize: 11 }}>
                                {m.avgTurns !== null && m.avgTurns !== undefined
                                  ? `均 ${fmtNum(m.avgTurns, 1)} 轮`
                                  : m.avgRound !== null
                                    ? `观测 ${fmtNum(m.avgRound, 1)} 轮`
                                    : '—'}
                              </span>
                            </div>
                          </td>

                          <td>
                            <div className="gs-mini-avatars">
                              {m.topHeroes.slice(0, 3).map((mh) => (
                                <img
                                  key={mh.heroId}
                                  src={heroAvatarUrl(mh.heroId)}
                                  alt={mh.name}
                                  title={`${mh.name}：${fmtInt(mh.count)} 次`}
                                  className="gs-mini-av"
                                  loading="lazy"
                                />
                              ))}
                            </div>
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                  <tfoot>
                    <tr>
                      <td className="is-left">
                        全地图合计（{sortedMapMatrix.length} 张图 · {periodShortLabel}）
                      </td>
                      <td>
                        {fmtInt(mapMetricMode === 'matches' ? mapMatrixTotals.matches : mapMatrixTotals.total)}
                      </td>
                      <td className="is-left gs-muted" style={{ fontWeight: 600, fontSize: 11.5 }}>
                        去重 {fmtInt(mapMatrixTotals.matches)} · 观战 {fmtInt(mapMatrixTotals.rooms)}
                      </td>
                      {CONCRETE_DIFFICULTIES.map((d) => (
                        <td key={d.key} style={{ color: mapMatrixTotals.perDiff[d.key] > 0 ? d.cssVar : 'var(--gs-ink-muted)' }}>
                          {mapMatrixTotals.perDiff[d.key] > 0 ? fmtInt(mapMatrixTotals.perDiff[d.key]) : '—'}
                        </td>
                      ))}
                      <td>{fmtPct(ov?.overallWinRate, 1)}</td>
                      <td className="gs-muted">—</td>
                    </tr>
                  </tfoot>
                </table>
              )}
            </div>
          </section>

          {/* Hot Chips Meta Leaderboard */}
          <section className="gs-panel" aria-label="热门筹码选用排行">
            <div className="gs-panel-head">
              <h2 className="gs-panel-title">
                <Cpu size={16} />
                <span>
                  热门筹码选用排行（{periodShortLabel} · {activeDiffMeta.label}）
                </span>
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
          </section>
        </div>
      )}

      {/* ═══════════════════════════════════════════════════════════════════════
          TAB 4: 4-Slot Comparison Matrix
         ═══════════════════════════════════════════════════════════════════════ */}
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
                  {fmtInt(st.picks)}{' '}
                  <span style={{ fontSize: 12, fontWeight: 500 }} className="gs-muted">
                    人次
                  </span>
                </div>
                <div className="gs-kpi-sub">
                  综合胜率：<strong className={`gs-win-text ${winRateTone(st.winRate)}`}>{fmtPct(st.winRate, 1)}</strong>
                </div>
              </div>
            ))}
          </section>

          <section className="gs-panel" aria-label="角色四号位对比矩阵">
            <div className="gs-panel-head">
              <h2 className="gs-panel-title">
                <span>
                  全角色 1·2·3·4 号位出场偏好与胜率矩阵（{periodShortLabel} · {activeDiffMeta.label}）
                </span>
              </h2>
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

      {/* ═══════════════════════════════════════════════════════════════════════
          TAB 5: Hero Pair Synergies & Stacked Daily Trend
         ═══════════════════════════════════════════════════════════════════════ */}
      {data && viewTab === 'synergy' && (
        <section className="gs-syn-grid">
          <div className="gs-panel">
            <div className="gs-panel-head">
              <h2 className="gs-panel-title">
                <Swords size={16} />
                <span>
                  热门与高胜率双人组合（{periodShortLabel} · {activeDiffMeta.label}）
                </span>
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

          <StackedDailyTrendChart
            points={data.dailyTrend}
            isMonthMode={Boolean(month)}
            activeDifficulty={difficulty}
            title={
              month
                ? `${periodShortLabel} 逐日采集与难度堆叠（${periodRangeText}）`
                : '近 30 个活跃日采集与难度堆叠趋势'
            }
            badgeText={month ? `全月 ${data.dailyTrend.length} 日 · UTC+8` : '悬停柱条查看当日详情'}
          />
        </section>
      )}

      {/* Transparent Methodology Footnote */}
      <footer className="gs-footnote">
        <strong>口径说明：</strong>
        1. 「分场次难度统计」与星枢 QQ Bot 完全同源，按 <code>replay_meta</code> 与深度战报解析区分合作挑战五难度（极限 / 疯狂 / 噩梦 / 困难 / 普通 / 未确定），并按 <code>replayId</code> 严格去重、自动剔除人机 AI；
        2. 「自然月统计」严格按中国标准时间（UTC+8）自然月 <code>1 日 00:00:00</code> 至月底 <code>23:59:59</code> 切分，可精细查看任意月份的每日难度堆叠及各张地图的场次难度分布；
        3. 「官方全量生涯总场次」与各角色「官方生涯总场 / 拥有率 / 终突率」始终完整保留全库已同步账号与已录玩家的累计官方统计，不受月份或单难度筛选影响；
        4. 「平均轮次 / 倒地 / 伤害 / 转账」来自深度解析回放，「平均攻击 / 防御 / 血量上限 / 筹码 / 实时观测」来自星枢云端观战系统；全页仅公开聚合指标，零个人隐私暴露。
      </footer>
    </div>
  );
};
