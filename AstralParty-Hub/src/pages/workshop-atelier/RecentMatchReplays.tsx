import { useEffect, useMemo, useState, type CSSProperties, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { characterName, gameCatalog, pickStaticEmoteAsset, plainGameText } from '../../shared/gameLibrary';
import { matchModeName } from '../../shared/matchRating';
import { matchOwner, matchResult, matchResultIssue, replayLookupId } from '../../shared/matchResults';
import { hasCompleteRoster } from '../../shared/replayEvidence';
import { analyzeReplaySummaryById, type PublicPlayerMatch, type ReplayPlayerReport, type ReplaySummaryReport } from '../../shared/webCloudClient';
import { GameImage } from '../player/LibraryUI';
import {
  chipQualityTone,
  DEFAULT_SERVER,
  formatDuration,
  formatInt,
  formatTime,
  heroDisplayName,
  individualRank,
  isCooperativeReplay,
  isIndividualContest,
  lookupChip,
  playerSeatColor,
  replayOutcome,
  replayReportPerspective,
} from '../player/replay/replayShared';

type ReplayEntry =
  | { status: 'ready'; report: ReplaySummaryReport }
  | { status: 'error'; message: string };

/** 服务器实际还返回了星级、骰 6 次数、单次最高伤，但共用类型里没有声明，这里按可选字段补上。 */
type SettlementPlayer = ReplayPlayerReport & { stars?: number; battleDiceSixCount?: number; pkDamageMax?: number };
type StatKey = 'totalDamage' | 'realDamage' | 'totalInjured' | 'killCount' | 'totalDie' | 'movePoint' | 'treatmentScore' | 'battleDiceSixCount' | 'pkDamageMax' | 'totalGold' | 'transferOut' | 'transferIn';

/** best: 这一项是否标出全场最高（承受伤害、死亡越多越不好，不标）。与 QQ Bot「趴战绩」结算卡同口径。 */
const BATTLE_STATS: Array<{ key: StatKey; label: string; best: boolean }> = [
  { key: 'totalDamage', label: '输出伤害', best: true },
  { key: 'realDamage', label: '有效伤害', best: true },
  { key: 'totalInjured', label: '承受伤害', best: false },
  { key: 'killCount', label: '击倒', best: true },
  { key: 'totalDie', label: '死亡', best: false },
  { key: 'movePoint', label: '移动步数', best: true },
  { key: 'treatmentScore', label: '治疗', best: true },
  { key: 'battleDiceSixCount', label: '骰 6 次数', best: true },
  { key: 'pkDamageMax', label: '单次最高伤', best: true },
];
const ECONOMY_STATS: Array<{ key: StatKey; label: string; best: boolean }> = [
  { key: 'totalGold', label: '累计星币', best: true },
  { key: 'transferOut', label: '转账支出', best: true },
  { key: 'transferIn', label: '转账收入', best: true },
];

function statValue(p: SettlementPlayer, key: StatKey): number | null {
  const v = p[key];
  return typeof v === 'number' && Number.isFinite(v) ? v : null;
}

/** 把回放分析接口的英文报错换成玩家看得懂的话 */
function replayErrorText(e: unknown): string {
  const raw = e instanceof Error ? e.message : String(e);
  // 官方回放服务器已不保留这场回放
  if (/HTTP 404\b/.test(raw)) return '官方已不再保留这场回放（回放过期），无法分析。';
  if (/HTTP 429\b|频繁/.test(raw)) return '当前回放解析请求过于频繁，请稍等片刻再试。';
  if (/Failed to fetch|NetworkError|Load failed/i.test(raw)) return '网络连接失败，请检查网络后重试。';
  return `这场回放暂时无法分析：${raw}`;
}

function ReplaySummary({ report, selfUid }: { report: ReplaySummaryReport; selfUid: string }) {
  const { meta } = report;
  const players = report.players as SettlementPlayer[];
  const ownSeat = matchOwner(players, selfUid);
  const complete = hasCompleteRoster(report);
  const competitive = complete && isIndividualContest(meta.modeId, players.length);
  const cooperative = complete && isCooperativeReplay(meta.modeId, players.length);
  const top = (key: StatKey) => competitive && players.every(p => statValue(p, key) != null)
    ? Math.max(...players.map(p => p[key]!)) : 0;
  const tops = Object.fromEntries([...BATTLE_STATS, ...ECONOMY_STATS].map(s => [s.key, top(s.key)])) as Record<StatKey, number>;

  const statList = (p: SettlementPlayer, stats: typeof BATTLE_STATS, className: string) => (
    <dl className={className}>
      {stats.map(s => {
        const v = statValue(p, s.key);
        const best = s.best && v != null && v > 0 && v === tops[s.key];
        return (
          <div key={s.key} className={best ? 'is-best' : ''}>
            <dt>{s.label}</dt>
            <dd>{formatInt(v)}</dd>
          </div>
        );
      })}
    </dl>
  );

  return (
    <div className="pstats-replay">
      <p className="pstats-replay-meta">
        <strong>{meta.mapName || `地图 #${meta.mapId}`}</strong>
        <span>{replayReportPerspective(report)} · {replayOutcome(report).label}</span>
        {meta.difficultyName && <span>{meta.difficultyName}</span>}
        <span>{meta.rounds} 回合</span>
        <span>{formatDuration(meta.durationSec)}</span>
        {meta.roomMode && <span>{meta.roomMode}</span>}
        <span>回放 {report.replayId}</span>
      </p>
      <div className="pstats-settle-grid">
        {players.map(p => {
          const self = p === ownSeat;
          const rank = individualRank(report, p);
          const stars = Math.max(0, Math.min(3, p.stars ?? 0));
          return (
            <article
              key={p.id}
              className={`pstats-settle${self ? ' is-self' : ''}${rank === 1 ? ' is-mvp' : ''}`}
              style={{ '--seat': playerSeatColor(p, p.slot) } as CSSProperties}
            >
              <header className="pstats-settle-head">
                <GameImage className="pstats-settle-avatar" asset={pickStaticEmoteAsset(p.heroId, `replay:${p.id}`)} name={heroDisplayName(p)} />
                <div className="pstats-settle-id">
                  {/* 游戏昵称可能带 [color]、[size] 之类的富文本标记，这里只显示纯文字 */}
                  <strong title={plainGameText(p.nick)}>{plainGameText(p.nick)}{self && <em>我</em>}</strong>
                  <small>UID {p.pid}</small>
                  <span className="pstats-settle-hero">
                    <i>{p.label}</i><span title={heroDisplayName(p)}>{heroDisplayName(p)}</span>
                    {stars > 0 && <b aria-label={`${stars} 星`}>{'★'.repeat(stars)}</b>}
                  </span>
                </div>
                <div className="pstats-settle-tags">
                  {rank != null && <span className={rank === 1 ? 'pstats-settle-mvp' : undefined}>第 {rank} 名</span>}
                  {p.level > 0 && <span>Lv.{p.level}</span>}
                </div>
              </header>
              <div className="pstats-settle-chips">
                <small>筹码 · {p.relics.length} 枚<span>按拿取顺序</span></small>
                <div>
                  {p.relics.length === 0 ? <span className="pstats-settle-none">没有拿筹码</span> : p.relics.map((r, i) => {
                    const chip = lookupChip(r.id, r);
                    return (
                      <span key={`${r.id}:${i}`} className={`pstats-chip-icon is-${chipQualityTone(chip.quality)}`} title={`${chip.name}：${plainGameText(chip.desc || chip.description || '')}`}>
                        {chip.image ? <GameImage asset={chip.image} name={chip.name} /> : <em>{chip.name.slice(0, 2)}</em>}
                      </span>
                    );
                  })}
                </div>
              </div>
              {statList(p, BATTLE_STATS, 'pstats-settle-stats')}
              {statList(p, ECONOMY_STATS, 'pstats-settle-stats is-economy')}
            </article>
          );
        })}
      </div>
      <p className="pstats-settle-note">官方回放结算 · 筹码按拿取顺序排列
        {cooperative && ' · 结合输出、治疗和转账查看队伍贡献'}
        {competitive && ' · 金色表示该项全场最高，击倒数包含怪物'}
      </p>
    </div>
  );
}

/** 网页版「我的战绩分析」：公开战绩的最近几场，点开时才请求服务器分析那一场的回放（与 QQ Bot「趴战绩 N」同源）。 */
export function RecentMatchReplays({ matches, selfUid, renderStats }: {
  matches: readonly PublicPlayerMatch[];
  selfUid: string;
  renderStats?: (issues: ReadonlyMap<PublicPlayerMatch, string>) => ReactNode;
}) {
  const [openId, setOpenId] = useState<string | null>(null);
  const [replays, setReplays] = useState(() => new Map<string, ReplayEntry>());
  const sorted = useMemo(() => [...matches].sort((a, b) => b.time - a.time), [matches]);
  // Reuse summaries the viewer already opened. Never request every game for a statistic.
  const issues = useMemo(() => {
    const result = new Map<PublicPlayerMatch, string>();
    for (const m of sorted) {
      const cached = replays.get(replayLookupId(m.replayId));
      if (cached?.status !== 'ready') continue;
      const { meta, players } = cached.report;
      const issue = matchResultIssue(m, gameCatalog.modes, selfUid, { modeId: meta.modeId, win: meta.win, players });
      if (issue) result.set(m, issue);
    }
    return result;
  }, [sorted, selfUid, replays]);
  const activeId = openId && sorted.some(m => replayLookupId(m.replayId) === openId) ? openId : null;
  const entry = activeId ? replays.get(activeId) : undefined;

  // Only the visible row owns a request. Closing, switching or leaving the page
  // releases its slot. Cancelled loads never leave a cached loading/error state.
  useEffect(() => {
    if (!activeId || entry) return;
    const controller = new AbortController();
    const publish = (result: ReplayEntry) => {
      if (!controller.signal.aborted) setReplays(prev => new Map(prev).set(activeId, result));
    };
    void analyzeReplaySummaryById(activeId, DEFAULT_SERVER, controller.signal).then(
      report => publish({ status: 'ready', report }),
      (error: unknown) => publish({ status: 'error', message: replayErrorText(error) }),
    );
    return () => controller.abort();
  }, [activeId, entry]);

  if (!sorted.length) return renderStats?.(issues) ?? null;

  const retry = (replayId: string) => {
    setReplays(prev => {
      if (prev.get(replayId)?.status !== 'error') return prev;
      const next = new Map(prev);
      next.delete(replayId);
      return next;
    });
  };

  const toggle = (replayId: string) => {
    if (openId === replayId) {
      setOpenId(null);
      return;
    }
    setOpenId(replayId);
    retry(replayId);
  };

  return (
    <>
    {renderStats?.(issues)}
    <section className="pstats pstats-recent" aria-label="最近对局">
      <header className="pstats-head">
        <h2>最近对局</h2>
        <p>点开某一场，才会请求服务器分析这场的回放（每场约需几秒）。回放过期后就无法再分析。</p>
      </header>
      <ol className="pstats-recent-list">
        {sorted.map((m, i) => {
          const replayId = replayLookupId(m.replayId);
          const issue = issues.get(m);
          const result = matchResult(issue ? 0 : m.rank, m.mapId, gameCatalog.modes);
          const open = activeId === replayId;
          return (
            <li key={`${m.time}:${m.heroId}:${i}`} className={open ? 'is-open' : ''}>
              <button
                type="button"
                className="pstats-recent-row"
                onClick={() => replayId && toggle(replayId)}
                disabled={!replayId}
                aria-expanded={open}
              >
                <span className="pstats-recent-time">{formatTime(m.time)}</span>
                <GameImage className="pstats-avatar" asset={pickStaticEmoteAsset(m.heroId, `recent:${m.time}`)} name={characterName(m.heroId)} />
                <span className="pstats-recent-hero">
                  <strong>{characterName(m.heroId)}</strong>
                  <small>{matchModeName(m.mapId, gameCatalog.modes)}</small>
                </span>
                <span className={`pstats-recent-result is-${result.outcome}`} title={issue}>{issue ? '待核实' : result.label}</span>
                <span className="pstats-recent-toggle">{!replayId ? '无回放' : open ? '收起' : '单局复盘'}</span>
              </button>
              {open && (
                <div className="pstats-recent-detail">
                  {!entry ? (
                    <p className="pstats-recent-status">正在分析回放…</p>
                  ) : entry.status === 'error' ? (
                    <p className="pstats-recent-status is-error">
                      {entry.message}
                      <button type="button" className="pstats-more" onClick={() => retry(replayId)}>重试</button>
                    </p>
                  ) : (
                    <>
                      {issue && <p className="pstats-recent-status" role="status">{issue}，本页不计入个人胜率和平均名次。</p>}
                      <ReplaySummary report={entry.report} selfUid={selfUid} />
                      <Link className="pstats-full-replay" to={`/player/replay?mid=${encodeURIComponent(replayId)}&server=${DEFAULT_SERVER}`}>
                        完整复盘：逐轮棋盘、筹码三选一、经济流转 →
                      </Link>
                    </>
                  )}
                </div>
              )}
            </li>
          );
        })}
      </ol>
    </section>
    </>
  );
}
