import { useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { mergeCloudLibrary } from '../../shared/cloudLibrary';
import { gameCatalog, type LibraryAccount, type PlayedMatch } from '../../shared/gameLibrary';
import { readNativeLibrary, type NativeLibrary } from '../../shared/profileLibrary';
import { profileRequests } from '../../shared/profileRequests';
import { isTauriRuntime, webApiBaseUrl } from '../../shared/runtime';
import { useWindowReturn } from './useWindowReturn';

/**
 * 当前游戏账号的累计战绩（多少局、赢了多少局），主页和数据页共用。
 * 本机资料和云端同步的资料合并后再取；读不到就返回空。
 */

/** 星枢网页版的根地址；模组的网页（评论、收藏、作者的管理工具）都在它下面。 */
export const WEB_BASE_URL = 'https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub';
export const STATS_WEB_URL = `${WEB_BASE_URL}/stats`;

export interface Career {
  name: string;
  matches: number;
  wins: number;
  /** 最近一局。只有累计战绩、没有逐局记录时没有它。 */
  last?: PlayedMatch;
}

const CAREER_CACHE_KEY = 'xingshu.home.career.v1';

/** 上次读到的战绩，按玩家编号存。回到首页时先显示它，避免卡片跳一下。 */
function readCachedCareer(uid: number | null): Career | null {
  if (uid == null) return null;
  try {
    const raw = localStorage.getItem(CAREER_CACHE_KEY);
    if (!raw) return null;
    const parsed = JSON.parse(raw) as { uid?: string; career?: Career };
    if (parsed.uid !== String(uid) || !parsed.career) return null;
    const { name, matches, wins, last } = parsed.career;
    if (typeof matches !== 'number' || typeof wins !== 'number' || matches <= 0) return null;
    const known = [last?.time, last?.heroId, last?.mapId, last?.rank].every((value) => typeof value === 'number');
    return { name: String(name ?? ''), matches, wins, last: known ? last : undefined };
  } catch {
    return null;
  }
}

function writeCachedCareer(uid: number | null, career: Career | null) {
  try {
    if (uid != null && career) localStorage.setItem(CAREER_CACHE_KEY, JSON.stringify({ uid: String(uid), career }));
    else localStorage.removeItem(CAREER_CACHE_KEY);
  } catch {
    /* 存不了就算了，下次重新读 */
  }
}

function pickCareer(accounts: LibraryAccount[] | null | undefined, uid: number | null): Career | null {
  // 只认当前登录的游戏账号；没登录或对不上时不显示，避免把别的账号的战绩当成“我的”。
  if (!Array.isArray(accounts)) return null;
  if (uid == null) return null;
  const chosen = accounts.find(
    // 云端资料里的玩家编号可能是字符串，统一转成字符串再比（资料页也是这么比的）。
    (a) => String(a.snapshot.playerId) === String(uid) && a.official?.career && a.official.career.matches > 0,
  );
  if (!chosen?.official?.career) return null;
  return {
    name: chosen.snapshot.name,
    matches: chosen.official.career.matches,
    wins: chosen.official.career.wins,
    last: (chosen.snapshot.matches ?? []).reduce<PlayedMatch | undefined>((newest, match) => (newest && newest.time >= match.time ? newest : match), undefined),
  };
}

/** 战绩读得怎样了：busy 正在读，done 读到了结果（可能是没有），failed 没读到。 */
export type CareerReading = 'busy' | 'done' | 'failed';

export function useCareer(uid: number | null): { career: Career | null; reading: CareerReading; retry: () => void } {
  const [career, setCareer] = useState<Career | null>(() => readCachedCareer(uid));
  const [reading, setReading] = useState<CareerReading>('busy');
  // 打完一局回到星枢时重读一遍，“最近一局”才是刚打的那局。悄悄读，页面不变回“正在读取”。
  const [again, setAgain] = useState(0);
  const quiet = useRef(false);
  useWindowReturn(() => {
    quiet.current = true;
    setAgain((count) => count + 1);
  }, 30_000);

  useEffect(() => {
    return profileRequests.subscribePrivate((change) => {
      if (change === 'session') {
        setCareer(null);
        writeCachedCareer(null, null);
      }
    });
  }, []);

  useEffect(() => {
    if (!isTauriRuntime()) return;
    if (uid == null) {
      setCareer(null);
      return;
    }
    const controller = new AbortController();
    let timer: ReturnType<typeof setTimeout> | undefined;
    if (!quiet.current) {
      setCareer(readCachedCareer(uid));
      setReading('busy');
    }
    quiet.current = false;
    // 累计战绩在云端同步的那份资料里，和本机的合并后再取。
    const read = (tries: number) => void Promise.allSettled([
      invoke<LibraryAccount[]>('get_game_library'),
      readNativeLibrary(() => invoke<NativeLibrary>('get_cloud_game_library'), controller.signal),
    ]).then(([local, remote]) => {
      if (controller.signal.aborted) return;
      const accounts = mergeCloudLibrary(
        local.status === 'fulfilled' ? local.value : [],
        remote.status === 'fulfilled' ? remote.value.account ?? null : null,
      );
      // 还没有同步过账号资料时，不显示“我的战绩”。
      const fresh = pickCareer(accounts, uid);
      if (fresh) {
        setCareer(fresh);
        writeCachedCareer(uid, fresh);
      } else if (local.status === 'fulfilled' && remote.status === 'fulfilled') {
        // 两边都读成功却没有战绩，才认为确实没有；读取失败时保留上次的数字。
        setCareer(null);
        writeCachedCareer(uid, null);
      }
      // 刚去点了同步、云端还没做完：隔几秒再读，同步好了数字会自己出来。
      if (!fresh && remote.status === 'fulfilled' && remote.value.sync?.status === 'running' && tries < 30) {
        timer = setTimeout(() => read(tries + 1), 6000);
        return;
      }
      setReading(remote.status === 'fulfilled' ? 'done' : 'failed');
    });
    read(0);
    return () => {
      controller.abort();
      clearTimeout(timer);
    };
  }, [uid, again]);

  return { career, reading, retry: () => setAgain((count) => count + 1) };
}

// -- 全服最近在玩谁 --------------------------------------------------------------

export interface HotHero {
  heroId: number;
  name: string;
  /** 出场率，百分数（18.2 就是 18.2%）。 */
  pickRate: number;
}

export interface HotHeroes {
  days: number;
  /** 这几天全服一共多少局；接口没给时是 0。 */
  matches: number;
  heroes: HotHero[];
}

const HOT_DAYS = 7;
const HOT_TOP = 5;
const HOT_CACHE_KEY = 'xingshu.data.hotHeroes.v1';
/** 缓存只是为了一进页面就有东西看；超过这个时间才重新问服务器。 */
const HOT_CACHE_TTL_MS = 30 * 60 * 1000;

function readHotCache(): { at: number; data: HotHeroes } | null {
  try {
    const parsed = JSON.parse(localStorage.getItem(HOT_CACHE_KEY) || 'null') as { at: number; data: HotHeroes } | null;
    return parsed?.data?.heroes?.length && parsed.data.days === HOT_DAYS ? parsed : null;
  } catch {
    return null;
  }
}

/** 角色名优先用本机图鉴里的；图鉴里没有（新角色）才用服务器给的，并去掉里面的标记。 */
function heroName(heroId: number, fromServer: string): string {
  const known = gameCatalog.characters.find((c) => c.id === heroId)?.name;
  return known || String(fromServer || '').replace(/<[^>]*>/g, '').trim() || `#${heroId}`;
}

async function fetchHotHeroes(signal: AbortSignal): Promise<HotHeroes> {
  const res = await fetch(`${webApiBaseUrl()}/api/stats/matches?slot=all&mode=all&days=${HOT_DAYS}`, { signal });
  if (!res.ok) throw new Error(`HTTP ${res.status}`);
  const payload = (await res.json()) as {
    overview?: { uniqueMatches?: number };
    heroes?: Array<{ heroId: number; name: string; picks: number; pickRate: number }>;
  };
  const heroes = [...(payload.heroes || [])]
    .filter((h) => Number.isFinite(h.pickRate) && h.pickRate > 0)
    .sort((a, b) => b.picks - a.picks)
    .slice(0, HOT_TOP)
    .map((h) => ({ heroId: h.heroId, name: heroName(h.heroId, h.name), pickRate: h.pickRate }));
  return { days: HOT_DAYS, matches: Number(payload.overview?.uniqueMatches) || 0, heroes };
}

// 这个接口一次要 3 到 5 秒（它返回的是整张统计页的数据）。所以不等进了数据页才读：
// 启动器一打开就在后台读好放着，所有地方共用这一次请求和同一份结果。

export interface HotState {
  hot: HotHeroes | null;
  /** 还没有可以显示的东西，正在读。读到了或读失败了都是 false。 */
  loading: boolean;
}

const firstCache = readHotCache();
let hotState: HotState = { hot: firstCache?.data ?? null, loading: false };
let hotFetchedAt = firstCache?.at ?? 0;
let hotRequest: Promise<void> | null = null;
const hotListeners = new Set<() => void>();

function setHotState(next: HotState) {
  hotState = next;
  hotListeners.forEach((listener) => listener());
}

/** 需要时在后台读一次全服出场率；已经在读、或者手上的还新鲜，就什么都不做。 */
export function warmHotHeroes(): void {
  if (hotRequest || (hotState.hot && Date.now() - hotFetchedAt < HOT_CACHE_TTL_MS)) return;
  const controller = new AbortController();
  // 手上有旧的就先显示旧的，悄悄换新；什么都没有才算“正在读”。
  if (!hotState.hot) setHotState({ hot: null, loading: true });
  hotRequest = fetchHotHeroes(controller.signal)
    .then((data) => {
      if (data.heroes.length === 0) {
        setHotState({ hot: hotState.hot, loading: false });
        return;
      }
      hotFetchedAt = Date.now();
      setHotState({ hot: data, loading: false });
      try {
        localStorage.setItem(HOT_CACHE_KEY, JSON.stringify({ at: hotFetchedAt, data }));
      } catch {
        /* 存不进缓存不影响显示 */
      }
    })
    .catch(() => {
      // 读不到就保持现状：有旧的用旧的，没有就不显示
      setHotState({ hot: hotState.hot, loading: false });
    })
    .finally(() => {
      hotRequest = null;
    });
}

const subscribeHot = (listener: () => void) => {
  hotListeners.add(listener);
  return () => {
    hotListeners.delete(listener);
  };
};

/** 最近 7 天全服出场最多的几个角色。读不到时 hot 是 null、loading 是 false，页面上整块不显示。 */
export function useHotHeroes(): HotState {
  const state = useSyncExternalStore(subscribeHot, () => hotState);
  useEffect(() => {
    warmHotHeroes();
  }, []);
  return state;
}
