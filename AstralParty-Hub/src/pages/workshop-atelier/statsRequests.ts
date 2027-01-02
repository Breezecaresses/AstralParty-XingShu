import { ProfileRateLimit, ProfileRequests, retryAt } from '../../shared/profileRequests.ts';

type Filters = { slot: string; mode: string; difficulty: string; days: number; arenaId: number; month: string; mutator?: number };
type StatsPayload = {
  cacheTtlSeconds?: number;
  filters?: object;
  overview: object;
  mapDifficultyMatrix?: unknown[];
  availableMonths?: unknown[];
  heroes: unknown[]; maps: unknown[]; chips: unknown[]; synergies: unknown[]; dailyTrend: unknown[];
  mutators?: unknown[];
};

// Use the actual wire query as the cache and render key. Days are immaterial for a selected month.
export function statsQuery({ slot, mode, difficulty, days, arenaId, month, mutator = 0 }: Filters) {
  const params = new URLSearchParams({ slot, mode, difficulty });
  if (month) params.set('month', month);
  else params.set('days', String(days));
  if (arenaId !== 0) params.set('arenaId', String(arenaId));
  if (mutator > 0) params.set('mutator', String(mutator));
  return params.toString();
}

function record(value: unknown): value is Record<string, unknown> {
  return !!value && typeof value === 'object' && !Array.isArray(value);
}

function rows(value: unknown): value is Record<string, unknown>[] {
  return Array.isArray(value) && value.every(record);
}

function complete(data: StatsPayload) {
  const overview = data?.overview;
  if (!record(overview) || !record(overview.modeBreakdown) || !rows(overview.slotTotals)
      || (overview.difficultySummary != null && !rows(overview.difficultySummary))
      || (overview.mapDifficultyVariants != null && !rows(overview.mapDifficultyVariants))
      || (data.availableMonths != null && !rows(data.availableMonths))
      || (data.mutators != null && !(rows(data.mutators) && data.mutators.every(m => m.topHeroes == null || rows(m.topHeroes))))) return false;
  const mapRows = (value: unknown) => rows(value) && value.every(m =>
    (m.difficultyDetails == null || rows(m.difficultyDetails)) && rows(m.topHeroes));
  return rows(data.heroes) && data.heroes.every(h => typeof h.name === 'string'
      && (h.slang == null || typeof h.slang === 'string')
      && (h.aliases == null || (Array.isArray(h.aliases) && h.aliases.every(a => typeof a === 'string')))
      && record(h.career) && rows(h.slotStats) && rows(h.topChips)
      && (h.difficultyStats == null || rows(h.difficultyStats)))
    && mapRows(data.maps) && (data.mapDifficultyMatrix == null || mapRows(data.mapDifficultyMatrix))
    && rows(data.chips) && data.chips.every(c => rows(c.topHeroes))
    && rows(data.synergies) && rows(data.dailyTrend) && data.dailyTrend.every(p => typeof p.date === 'string');
}

// Older deployments echo only a subset. Never label an explicit mismatch as the current selection.
function matchesQuery(key: string, echo?: object) {
  if (echo == null) return true;
  if (!record(echo)) return false;
  const sent = new URLSearchParams(key.slice(key.indexOf('?') + 1));
  if (!sent.has('arenaId')) sent.set('arenaId', '0');
  if (!sent.has('month')) sent.set('month', '');
  if (!sent.has('mutator')) sent.set('mutator', '0');
  for (const [field, expected] of sent) {
    if (echo[field] != null && String(echo[field]) !== expected) return false;
  }
  return true;
}

// A separate budget: browsing rankings should not consume a player's profile quota.
const requests = new ProfileRequests(() => Date.now(), 8);

export async function readStats<T extends StatsPayload>(
  key: string, signal: AbortSignal, refresh = false, transport: typeof fetch = fetch,
): Promise<T> {
  // Avoid starting the first request twice when a view remounts immediately.
  await Promise.resolve();
  signal.throwIfAborted();
  try {
    return await requests.read('public', key, async (shared, capExpiry) => {
      requests.reserveHttp();
      const response = await transport(key, { signal: shared, cache: refresh ? 'no-cache' : 'default' });
      shared.throwIfAborted();
      if (!response.ok) {
        void response.body?.cancel().catch(() => {});
        if (response.status === 429 || (response.status === 503 && response.headers.has('Retry-After'))) {
          throw requests.throttle(retryAt(response.headers.get('Retry-After')));
        }
        throw new Error(`HTTP ${response.status}`);
      }
      const data = await response.json() as T;
      shared.throwIfAborted();
      if (!complete(data)) throw new Error('统计结果不完整，请稍后重试。');
      if (!matchesQuery(key, data.filters)) throw new Error('统计结果与当前筛选不符，请重新读取。');
      const seconds = Number.isFinite(data.cacheTtlSeconds) ? data.cacheTtlSeconds! : 60;
      capExpiry(Date.now() + Math.max(0, Math.min(120, seconds)) * 1000);
      return data;
    }, signal, refresh);
  } catch (error) {
    if (error instanceof ProfileRateLimit) {
      const seconds = Math.max(1, Math.ceil((error.until - Date.now()) / 1000));
      throw new Error(`统计查询暂时受限，请在 ${seconds} 秒后重试。`);
    }
    if (!signal.aborted && error instanceof Error && error.name === 'AbortError') {
      throw new Error('统计查询超时，请稍后再试。');
    }
    throw error;
  }
}
