import { useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { homeCareer, homeLibraryQuery } from '../../shared/cloudLibrary';
import { gameCatalog, type LibraryAccount, type PlayedMatch } from '../../shared/gameLibrary';
import { careerTotals } from '../../shared/personalStats';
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
function readCachedCareer(uid: string | null): Career | null {
  if (uid == null) return null;
  try {
    const raw = localStorage.getItem(CAREER_CACHE_KEY);
    if (!raw) return null;
    const parsed = JSON.parse(raw) as { uid?: string; career?: Career };
    if (parsed.uid !== uid || !parsed.career) return null;
    const { name, last } = parsed.career;
    const totals = careerTotals(parsed.career);
    if (!totals) return null;
    const known = [last?.time, last?.heroId, last?.mapId, last?.rank].every((value) => typeof value === 'number');
    return { name: String(name ?? ''), ...totals, last: known ? last : undefined };
  } catch {
    return null;
  }
}

function writeCachedCareer(uid: string | null, career: Career | null) {
  try {
    if (uid != null && career) localStorage.setItem(CAREER_CACHE_KEY, JSON.stringify({ uid, career }));
    else localStorage.removeItem(CAREER_CACHE_KEY);
  } catch {
    /* 存不了就算了，下次重新读 */
  }
}

/** 战绩读得怎样了：busy 正在读，done 读到了结果（可能是没有），failed 没读到。 */
export type CareerReading = 'busy' | 'done' | 'failed';

// 首页和数据页共用尚未返回的本机调用。调用结束即释放，换登录或同步后也不能沿用。
let pendingHistory: { uid: string; session: number; started: number; read: Promise<LibraryAccount[]> } | undefined;
function readHomeHistory(uid: string) {
  // 本机返回的 playerId 是 JSON 数字，超出精确范围时只采用已校验的云端资料。
  if (!Number.isSafeInteger(Number(uid))) return Promise.resolve([]);
  const session = profileRequests.privateSession;
  const started = Date.now();
  if (pendingHistory?.uid === uid && pendingHistory.session === session &&
      started >= pendingHistory.started && started - pendingHistory.started < 5000) return pendingHistory.read;
  const read = invoke<LibraryAccount[]>('get_game_library', { query: homeLibraryQuery(uid) });
  pendingHistory = { uid, session, read, started };
  const release = () => { if (pendingHistory?.read === read) pendingHistory = undefined; };
  void read.then(release, release);
  return read;
}

function careerUid(player: number | null) {
  if (player == null) return null;
  if (Number.isSafeInteger(player)) return String(player);
  // 两个长 UID 可能被旧入口转换为同一个数字。只认登录接口给出的完整字符串。
  const verified = profileRequests.cloudOwner;
  return verified && /^[1-9]\d{0,17}$/.test(verified) && Number(verified) === player ? verified : null;
}

export function useCareer(player: number | null): { career: Career | null; reading: CareerReading; retry: () => void } {
  const uid = careerUid(player);
  const [saved, setSaved] = useState(() => ({ uid, career: readCachedCareer(uid) }));
  const [reading, setReading] = useState<CareerReading>('busy');
  const [again, setAgain] = useState(0);
  const quietFor = useRef<string | null>(null);
  const hydrated = useRef(uid);
  const waitingForPage = useRef(false);
  const invalidCounts = useRef<{ uid: string; session: number; retry: boolean } | null>(null);
  useWindowReturn(() => {
    if (waitingForPage.current) return;
    quietFor.current = uid;
    setAgain((count) => count + 1);
  }, 30_000);

  useEffect(() => {
    if (!isTauriRuntime()) return;
    const invalid = invalidCounts.current;
    invalidCounts.current = null;
    const controller = new AbortController();
    const signal = controller.signal;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const stop = () => {
      controller.abort();
      clearTimeout(timer);
      waitingForPage.current = false;
    };
    const off = profileRequests.subscribePrivate(change => {
      if (change === 'local-sync' || change === 'sync') {
        // 云端和本机可能只有一边刚返回。同步后丢弃整对旧结果，保留屏幕上的战绩直到新结果就绪。
        if (uid != null && !signal.aborted) {
          stop();
          quietFor.current = uid;
          setAgain(count => count + 1);
        }
        return;
      }
      if (change !== 'session') return;
      // 云端可能已经返回，还在等本机战绩。退出后不能再写回上一人的数字。
      stop();
      hydrated.current = null;
      quietFor.current = null;
      setSaved({ uid: null, career: null });
      writeCachedCareer(null, null);
    });
    const offOwner = profileRequests.subscribeOwner(() => {
      // 同一个 UID 重新登录时，组件可能没有经历中间的空账号渲染。
      if ((signal.aborted && uid != null && profileRequests.cloudOwner === uid) ||
          (player != null && !Number.isSafeInteger(player) && careerUid(player) !== uid)) {
        setAgain(count => count + 1);
      }
    });
    const read = async (tries: number) => {
      if (signal.aborted || uid == null) return;
      if (document.hidden) {
        waitingForPage.current = true;
        document.addEventListener('visibilitychange', () => {
          waitingForPage.current = false;
          void read(tries);
        }, { once: true, signal });
        return;
      }
      // 计数异常的回执可能仍在共享缓存里。只有本人明确重试才重新请求，返回前台照常读缓存。
      const force = tries === 0 && invalid?.retry === true && invalid.uid === uid &&
        profileRequests.cloudOwner === uid && invalid.session === profileRequests.privateSession;
      const cloud = readNativeLibrary(() => invoke<NativeLibrary>('get_cloud_game_library'), signal, force);
      // 同步期间可能仍附上整份旧战绩。首次并行读取，之后只问进度，结束再核对最新一局。
      const history = tries === 0 ? readHomeHistory(uid) : cloud.then(data => {
        if (signal.aborted || (data.sync?.status === 'running' && tries < 30)) return null;
        return readHomeHistory(uid);
      });
      const [local, remote] = await Promise.allSettled([history, cloud]);
      if (signal.aborted) return;
      if (remote.status === 'rejected' || (remote.value.identity?.uid ?? null) !== profileRequests.cloudOwner ||
          (remote.value.identity && remote.value.identity.uid !== uid)) {
        setReading('failed');
        return;
      }
      const running = remote.value.sync?.status === 'running';
      if (running && tries < 30) {
        timer = setTimeout(() => void read(tries + 1), 6000);
        if (tries > 0) return;
      }
      const counters = remote.value.account?.official?.career;
      const fresh = homeCareer(local.status === 'fulfilled' && Array.isArray(local.value) ? local.value : [], remote.value.account, uid);
      if (fresh) {
        setSaved({ uid, career: fresh });
        writeCachedCareer(uid, fresh);
      } else if (running && tries < 30) {
        return;
      } else if (counters != null && (counters.matches !== 0 || counters.wins !== 0)) {
        // homeCareer 已校验有战绩的计数。只有明确的零局零胜才能当成空战绩。
        invalidCounts.current = { uid, session: profileRequests.privateSession, retry: false };
        setReading('failed');
        return;
      } else if (local.status === 'fulfilled' && local.value && !running) {
        // 两边都读完且确认没有数据，才清掉旧数字。
        setSaved({ uid, career: null });
        writeCachedCareer(uid, null);
      }
      setReading('done');
    };
    if (uid == null) {
      hydrated.current = null;
      setSaved({ uid: null, career: null });
      if (player != null) setReading('failed');
    } else {
      if (hydrated.current !== uid) {
        hydrated.current = uid;
        setSaved({ uid, career: readCachedCareer(uid) });
      }
      if (quietFor.current !== uid) setReading('busy');
      void read(0);
    }
    quietFor.current = null;
    return () => {
      offOwner();
      off();
      stop();
    };
  }, [player, uid, again]);

  // 切换账号的第一次渲染在上一个 effect 清理之前。
  return {
    career: saved.uid === uid ? saved.career : null,
    reading: saved.uid === uid ? reading : 'busy',
    retry: () => {
      const invalid = invalidCounts.current;
      if (invalid && invalid.uid === uid) invalid.retry = true;
      setAgain((count) => count + 1);
    },
  };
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
    if (!parsed || !Number.isFinite(parsed.at) || parsed.at > Date.now() ||
      parsed.data?.days !== HOT_DAYS || !Number.isFinite(parsed.data.matches)) return null;
    const heroes = parsed.data.heroes;
    return Array.isArray(heroes) && heroes.length > 0 && heroes.length <= HOT_TOP &&
      heroes.every(h => h && Number.isFinite(h.heroId) && typeof h.name === 'string' && Number.isFinite(h.pickRate))
      ? parsed : null;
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
let hotRetryAt = 0;
const hotListeners = new Set<() => void>();

function setHotState(next: HotState) {
  hotState = next;
  hotListeners.forEach((listener) => listener());
}

/** 需要时在后台读一次全服出场率；已经在读、或者手上的还新鲜，就什么都不做。 */
export function warmHotHeroes(): void {
  if (hotRequest || Date.now() < hotRetryAt || (hotState.hot && Date.now() - hotFetchedAt < HOT_CACHE_TTL_MS)) return;
  if (document.hidden) {
    document.addEventListener('visibilitychange', warmHotHeroes, { once: true });
    return;
  }
  const controller = new AbortController();
  const timeout = setTimeout(() => controller.abort(), 15_000);
  // 手上有旧的就先显示旧的，悄悄换新；什么都没有才算“正在读”。
  if (!hotState.hot) setHotState({ hot: null, loading: true });
  hotRequest = fetchHotHeroes(controller.signal)
    .then((data) => {
      if (data.heroes.length === 0) {
        hotRetryAt = Date.now() + 30_000;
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
      hotRetryAt = Date.now() + 30_000;
      setHotState({ hot: hotState.hot, loading: false });
    })
    .finally(() => {
      clearTimeout(timeout);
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
