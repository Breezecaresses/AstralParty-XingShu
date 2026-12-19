import { useCallback, useEffect, useMemo, useRef, useState, type FormEvent } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { PersonalStatsPanel } from '../player/PersonalStatsPanel';
import { RecentMatchReplays } from './RecentMatchReplays';
import type { StatsMatch } from '../../shared/personalStats';
import { plainGameText, type PlayedMatch } from '../../shared/gameLibrary';
import { reviewedMatches } from '../../shared/matchResults';
import { useWebCloudState } from '../../shared/useWebCloudState';
import { fetchPublicPlayer, type PublicPlayerSnapshot } from '../../shared/webCloudClient';

// 与「对战记录」页的 UID 查询共用同一个记忆，查过一次两边都会自动填好
const LAST_UID_KEY = 'xingshu.public.lastUid';
const UID_PATTERN = /^\d{1,18}$/;

function readLastUid() {
  try {
    return localStorage.getItem(LAST_UID_KEY) || '';
  } catch {
    return '';
  }
}

/** 把接口的英文报错换成玩家看得懂的话 */
function lookupErrorText(e: unknown): string {
  const raw = e instanceof Error ? e.message : String(e);
  // 官方对不存在的 UID 返回 code 10013
  if (/code 10013\b/.test(raw)) return '没有找到这个 UID 的玩家，请确认 UID 是否输入正确。';
  if (/HTTP 429\b|频繁/.test(raw)) return '公开战绩查询过于频繁，请稍等片刻再试。';
  if (/Failed to fetch|NetworkError|Load failed/i.test(raw)) return '网络连接失败，请检查网络后重试。';
  return `查询失败：${raw}`;
}

type Source =
  | { kind: 'cloud'; name: string; playerId: string; records: readonly PlayedMatch[] }
  | { kind: 'public'; player: PublicPlayerSnapshot };

/** 网页版「我的战绩分析」：已登录云端账号就直接分析自己的全部战绩，否则输入 UID 查公开战绩。 */
export function PersonalStatsPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const webCloud = useWebCloudState();
  const cloudAccount = webCloud.libraryAccount;
  const cloudMatches = cloudAccount?.snapshot.matches;

  const [uid, setUid] = useState(() => searchParams.get('uid') || readLastUid());
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');
  const urlUid = searchParams.get('uid');
  const [publicPlayer, setPublicPlayer] = useState<PublicPlayerSnapshot | null>(null);
  // Derive private rows directly from the live login. A logout, account
  // switch or new sync must also invalidate the replay list immediately.
  const source = useMemo<Source | null>(() => {
    if (publicPlayer) return { kind: 'public', player: publicPlayer };
    if (urlUid || error || !cloudMatches?.length || String(cloudAccount?.snapshot.playerId) !== String(webCloud.account?.uid)) return null;
    return { kind: 'cloud', name: cloudAccount?.snapshot.name || '我的云端账号',
      playerId: String(cloudAccount?.snapshot.playerId), records: cloudMatches };
  }, [publicPlayer, urlUid, error, cloudMatches, cloudAccount, webCloud.account]);
  // 连续查询时只采用最后一次的结果，避免先发的请求后返回把新结果覆盖掉
  const lookupSeq = useRef(0);
  const autoLookedUpUid = useRef<string | null>(null);

  const lookup = useCallback(async (target: string) => {
    const clean = target.trim();
    if (!UID_PATTERN.test(clean)) {
      setError('UID 应为纯数字，可在游戏内个人资料页查看。');
      return;
    }
    const seq = ++lookupSeq.current;
    autoLookedUpUid.current = clean;
    setLoading(true);
    setError('');
    try {
      const player = await fetchPublicPlayer(clean);
      if (seq !== lookupSeq.current) return;
      autoLookedUpUid.current = player.uid || clean;
      setPublicPlayer(player);
      setSearchParams({ uid: player.uid || clean }, { replace: true });
      try {
        localStorage.setItem(LAST_UID_KEY, player.uid || clean);
      } catch {
        // 浏览器禁用存储时忽略
      }
    } catch (e) {
      if (seq !== lookupSeq.current) return;
      // 查询失败时清掉上一个玩家的数据，免得把旧数据误认成这个 UID 的
      setPublicPlayer(null);
      setError(lookupErrorText(e));
    } finally {
      if (seq === lookupSeq.current) setLoading(false);
    }
  }, [setSearchParams]);

  // 链接带 ?uid= 时仅在该 UID 尚未查询过时自动查，避免云端账号刷新重复触发公开查询
  useEffect(() => {
    if (urlUid && UID_PATTERN.test(urlUid) && autoLookedUpUid.current !== urlUid) {
      setUid(urlUid);
      void lookup(urlUid);
    }
  }, [urlUid, lookup]);

  const onSubmit = (e: FormEvent) => {
    e.preventDefault();
    void lookup(uid);
  };

  const records: readonly StatsMatch[] | null = source
    ? (source.kind === 'cloud' ? source.records : source.player.matches ?? null)
    : null;
  const recentMatches = useMemo(() => {
    if (!source) return null;
    if (source.kind === 'public') return source.player.matches ?? null;
    return [...source.records].sort((a, b) => b.time - a.time).slice(0, 10);
  }, [source]);
  const recentSelfUid = source
    ? (source.kind === 'public' ? source.player.uid : source.playerId)
    : '';
  const recentKey = source
    ? (source.kind === 'public' ? `public:${source.player.uid}` : `cloud:${source.playerId || source.name}`)
    : '';
  const sourceNote =
    source?.kind === 'cloud'
      ? '云端账号已保存的全部战绩'
      : source?.kind === 'public'
        ? '公开战绩'
        : undefined;

  return (
    <div className="pstats-page">
      <header className="pstats-page-head">
        <span className="pstats-eyebrow">PERSONAL STATS · 个人战绩分析</span>
        <h1>我的战绩分析</h1>
        <p>
          看看自己哪个角色最拿手、哪个模式胜率最高、最近状态是上升还是下滑。全服数据请看 <Link to="/stats">数据统计</Link>，或直接前往 <Link to="/player/replay">深度回放复盘</Link>。
        </p>
      </header>

      <form className="pstats-lookup" onSubmit={onSubmit}>
        <input
          inputMode="numeric"
          placeholder="输入游戏 UID"
          aria-label="游戏 UID"
          value={uid}
          onChange={e => setUid(e.target.value)}
        />
        <button type="submit" className="pstats-btn pstats-btn-primary" disabled={loading || !uid.trim()}>
          {loading ? '查询中…' : '查询公开战绩'}
        </button>
        {cloudMatches?.length ? (
          <button
            type="button"
            className="pstats-btn pstats-btn-secondary"
            onClick={() => {
              autoLookedUpUid.current = null;
              lookupSeq.current++;
              setLoading(false);
              setPublicPlayer(null);
              setError('');
              setSearchParams({}, { replace: true });
            }}
          >
            用我的云端账号（{cloudMatches.length} 场）
          </button>
        ) : (
          <span className="pstats-login-hint">想看全部战绩？请在星枢启动器的「对战记录」中查看</span>
        )}
      </form>

      {error && <div className="pstats-error" role="alert">{error}</div>}

      {source && (
        <div className="pstats-player">
          {source.kind === 'cloud' ? (
            <strong>{source.name}</strong>
          ) : (
            <>
              <strong>{plainGameText(source.player.nick) || `玩家 ${source.player.uid}`}</strong>
              <span>UID {source.player.uid} · Lv.{source.player.level}</span>
              {source.player.career?.matches ? (
                <span>
                  官方生涯 {source.player.career.matches} 场 · {source.player.career.wins ?? 0} 胜
                </span>
              ) : null}
            </>
          )}
        </div>
      )}

      {source && (records?.length && recentMatches ? (
        <RecentMatchReplays key={recentKey} matches={recentMatches} selfUid={recentSelfUid}
          renderStats={issues => (
            <PersonalStatsPanel
              records={reviewedMatches(records, issues)}
              sourceNote={issues.size ? `${sourceNote} · ${issues.size} 场结果待核实` : sourceNote}
              recentOnly={source.kind === 'public'}
              career={source.kind === 'public' ? source.player.career : null}
            />
          )}
        />
      ) : (
        <div className="pstats-empty">这个账号暂时没有可分析的对局记录。</div>
      ))}

      {!source && !loading && !error && (
        <div className="pstats-empty">输入游戏 UID，查询最近的公开战绩。</div>
      )}
    </div>
  );
}
