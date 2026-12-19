import React, { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { invoke } from '@tauri-apps/api/core';
import { ArrowUpRight } from 'lucide-react';
import { mergeCloudLibrary } from '../../shared/cloudLibrary';
import type { LibraryAccount } from '../../shared/gameLibrary';
import { readNativeLibrary, type NativeLibrary } from '../../shared/profileLibrary';
import { profileRequests } from '../../shared/profileRequests';
import { assetUrl, isTauriRuntime, openExternalUrl, webApiBaseUrl } from '../../shared/runtime';
import { RichGameName } from '../../components/common/RichGameName';

/**
 * 启动器首页的数据卡片：左边是当前账号的累计战绩，右边是近 7 天全库最热门的角色。
 *
 * 全库统计是星枢独有的内容，放在首页第一眼能看到的位置。
 * 数据读不到时整块（或对应的半边）不显示，不放“暂无数据”之类的占位。
 */

interface HotHero {
  heroId: number;
  name: string;
  pickRate: number;
}

interface HomeStats {
  matches: number;
  heroes: HotHero[];
}

const DAYS = 7;
const TOP_N = 5;
const STATS_WEB_URL = 'https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/stats';
const CACHE_KEY = 'xingshu.home.stats.v1';
/** 缓存只用来让卡片立刻出现；超过这个时间才重新请求。 */
const CACHE_TTL_MS = 30 * 60 * 1000;

function readCache(): { at: number; data: HomeStats } | null {
  try {
    const raw = localStorage.getItem(CACHE_KEY);
    if (!raw) return null;
    const parsed = JSON.parse(raw) as { at: number; data: HomeStats };
    return parsed?.data?.heroes?.length ? parsed : null;
  } catch {
    return null;
  }
}

async function fetchHomeStats(signal?: AbortSignal): Promise<HomeStats> {
  const res = await fetch(`${webApiBaseUrl()}/api/stats/matches?slot=all&mode=all&days=${DAYS}`, { signal });
  if (!res.ok) throw new Error(`HTTP ${res.status}`);
  const payload = (await res.json()) as {
    overview?: { uniqueMatches?: number };
    heroes?: Array<{ heroId: number; name: string; picks: number; pickRate: number }>;
  };
  const heroes = [...(payload.heroes || [])]
    .sort((a, b) => b.picks - a.picks)
    .slice(0, TOP_N)
    .map((h) => ({ heroId: h.heroId, name: h.name, pickRate: h.pickRate }));
  return { matches: payload.overview?.uniqueMatches ?? 0, heroes };
}

// 与数据统计页相同的头像规则。
function heroAvatarUrl(heroId: number): string {
  if (heroId >= 101 && heroId <= 130) {
    return assetUrl(`catalog/UT_AccountHeadShot_709${String(heroId - 100).padStart(2, '0')}.webp`);
  }
  if (heroId >= 301 && heroId <= 399) {
    return assetUrl(`catalog/UT_AccountHeadShot_709${heroId}.webp`);
  }
  return assetUrl('brand/xingshu.svg');
}

interface Career {
  name: string;
  matches: number;
  wins: number;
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
    const { name, matches, wins } = parsed.career;
    if (typeof matches !== 'number' || typeof wins !== 'number' || matches <= 0) return null;
    return { name: String(name ?? ''), matches, wins };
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

function pickCareer(accounts: LibraryAccount[], uid: number | null): Career | null {
  // 只认当前登录的游戏账号；没登录或对不上时不显示，避免把别的账号的战绩当成“我的”。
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
  };
}

export const HomeStatsCard: React.FC<{ zh: boolean; uid: number | null }> = ({ zh, uid }) => {
  const [stats, setStats] = useState<HomeStats | null>(() => readCache()?.data ?? null);
  const [career, setCareer] = useState<Career | null>(() => readCachedCareer(uid));

  useEffect(() => {
    const cached = readCache();
    if (cached && Date.now() - cached.at < CACHE_TTL_MS) return;
    const controller = new AbortController();
    fetchHomeStats(controller.signal)
      .then((data) => {
        if (controller.signal.aborted || data.heroes.length === 0) return;
        setStats(data);
        try {
          localStorage.setItem(CACHE_KEY, JSON.stringify({ at: Date.now(), data }));
        } catch {
          // 存不进缓存不影响显示。
        }
      })
      .catch(() => {
        // 读不到就保持现状（缓存或不显示），首页不为此报错。
      });
    return () => {
      controller.abort();
    };
  }, []);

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
    setCareer(readCachedCareer(uid));
    // 累计战绩在云端同步的那份资料里，复用 PR #6 共享云端缓存与限流总线后与本机合并。
    void Promise.allSettled([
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
    });
    return () => {
      controller.abort();
    };
  }, [uid]);

  if (!stats && !career) return null;

  const winRate = career && career.matches > 0 ? (career.wins / career.matches) * 100 : null;
  const maxRate = stats ? Math.max(...stats.heroes.map((h) => h.pickRate), 1) : 1;

  return (
    <section className="pcl-card pcl-home-stats" aria-label={zh ? '数据' : 'Stats'}>
      {career && (
        <div className="pcl-home-stats-me">
          <h2>{zh ? '我的战绩' : 'My record'}</h2>
          <p className="pcl-home-stats-name">
            <RichGameName text={career.name} fallback={String(uid ?? '')} />
          </p>
          <dl>
            <div>
              <dt>{zh ? '累计对局' : 'Matches'}</dt>
              <dd className="pcl-tabular">{career.matches.toLocaleString()}</dd>
            </div>
            <div>
              <dt>{zh ? '胜场' : 'Wins'}</dt>
              <dd className="pcl-tabular">{career.wins.toLocaleString()}</dd>
            </div>
            {winRate != null && (
              <div>
                <dt>{zh ? '胜率' : 'Win rate'}</dt>
                <dd className="pcl-tabular">{winRate.toFixed(1)}%</dd>
              </div>
            )}
          </dl>
          <Link to="/player/matches" className="pcl-home-stats-link">
            {zh ? '查看对战记录' : 'Match history'}
            <ArrowUpRight size={13} />
          </Link>
        </div>
      )}

      {stats && (
        <div className="pcl-home-stats-hot">
          <h2>
            {zh ? `近 ${DAYS} 天热门角色` : `Top picks, last ${DAYS} days`}
            {stats.matches > 0 && (
              <small className="pcl-tabular">
                {zh
                  ? `全库 ${stats.matches.toLocaleString()} 场对局`
                  : `${stats.matches.toLocaleString()} matches`}
              </small>
            )}
          </h2>
          <ol>
            {stats.heroes.map((hero) => (
              <li key={hero.heroId}>
                <img src={heroAvatarUrl(hero.heroId)} alt="" loading="lazy" />
                <span className="pcl-home-stats-hero">{hero.name}</span>
                <span className="pcl-home-stats-bar" aria-hidden="true">
                  <i style={{ width: `${(hero.pickRate / maxRate) * 100}%` }} />
                </span>
                <span className="pcl-home-stats-rate pcl-tabular">{hero.pickRate.toFixed(1)}%</span>
              </li>
            ))}
          </ol>
          {/* 完整统计页只在网页工坊里有，启动器里用系统浏览器打开。 */}
          <button type="button" className="pcl-home-stats-link" onClick={() => void openExternalUrl(STATS_WEB_URL)}>
            {zh ? '在网页打开完整统计' : 'Open full stats on the web'}
            <ArrowUpRight size={13} />
          </button>
        </div>
      )}
    </section>
  );
};
