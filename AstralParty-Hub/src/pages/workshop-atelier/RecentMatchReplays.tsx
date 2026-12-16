import { useMemo, useState, type CSSProperties } from 'react';
import { Link } from 'react-router-dom';
import { characterName, gameCatalog, pickStaticEmoteAsset, plainGameText } from '../../shared/gameLibrary';
import { matchModeName } from '../../shared/matchRating';
import { matchResult } from '../../shared/matchResults';
import { analyzeReplaySummaryById, type PublicPlayerMatch, type ReplayPlayerReport, type ReplaySummaryReport } from '../../shared/webCloudClient';
import { GameImage } from '../player/LibraryUI';
import {
  chipQualityTone,
  DEFAULT_SERVER,
  formatDuration,
  formatInt,
  formatTime,
  heroDisplayName,
  lookupChip,
  playerSeatColor,
} from '../player/replay/replayShared';

type ReplayEntry =
  | { status: 'loading' }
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
  { key: 'killCount', label: '击杀', best: true },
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

function pickMvpIndex(players: readonly SettlementPlayer[]): number {
  if (players.length <= 1) return -1;
  let mvpIdx = -1;
  let mvpScore = 0;
  players.forEach((p, idx) => {
    const realDmg = statValue(p, 'realDamage') ?? 0;
    const totalDmg = statValue(p, 'totalDamage') ?? 0;
    // 与 QQ Bot「趴战绩」同口径：优先按有效伤害评选，无有效伤害时回退至输出总伤
    const score = realDmg > 0 ? realDmg : totalDmg;
    if (score > mvpScore) {
      mvpScore = score;
      mvpIdx = idx;
    }
  });
  return mvpIdx;
}

function ReplaySummary({ report, selfUid }: { report: ReplaySummaryReport; selfUid: string }) {
  const { meta } = report;
  const players = report.players as SettlementPlayer[];
  const top = (key: StatKey) => Math.max(0, ...players.map(p => statValue(p, key) ?? 0));
  const tops = Object.fromEntries([...BATTLE_STATS, ...ECONOMY_STATS].map(s => [s.key, top(s.key)])) as Record<StatKey, number>;
  const mvpIdx = pickMvpIndex(players);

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
        {meta.difficultyName && <span>{meta.difficultyName}</span>}
        <span>{meta.rounds} 回合</span>
        <span>{formatDuration(meta.durationSec)}</span>
        {meta.roomMode && <span>{meta.roomMode}</span>}
        <span>回放 {report.replayId}</span>
      </p>
      <div className="pstats-settle-grid">
        {players.map((p, idx) => {
          const self = !!selfUid && String(p.pid) === selfUid;
          const mvp = idx === mvpIdx;
          const stars = Math.max(0, Math.min(3, p.stars ?? 0));
          return (
            <article
              key={p.id}
              className={`pstats-settle${self ? ' is-self' : ''}${mvp ? ' is-mvp' : ''}`}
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
                  {mvp && <span className="pstats-settle-mvp" title="全场有效伤害最高（同 QQ Bot 趴战绩口径）">MVP</span>}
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
      <p className="pstats-settle-note">官方回放结算 · 筹码按拿取顺序排列 · 金色高亮为本项全场最高（承受伤害、死亡不标）· MVP 为全场有效伤害最高</p>
    </div>
  );
}

/** 网页版「我的战绩分析」：公开战绩的最近几场，点开时才请求服务器分析那一场的回放（与 QQ Bot「趴战绩 N」同源）。 */
export function RecentMatchReplays({ matches, selfUid }: { matches: readonly PublicPlayerMatch[]; selfUid: string }) {
  const [openId, setOpenId] = useState<string | null>(null);
  const [replays, setReplays] = useState<Record<string, ReplayEntry>>({});
  const sorted = useMemo(() => [...matches].sort((a, b) => b.time - a.time), [matches]);

  if (!sorted.length) return null;

  const load = (replayId: string) => {
    setReplays(prev => ({ ...prev, [replayId]: { status: 'loading' } }));
    analyzeReplaySummaryById(replayId).then(
      report => setReplays(prev => ({ ...prev, [replayId]: { status: 'ready', report } })),
      (e: unknown) =>
        setReplays(prev => ({ ...prev, [replayId]: { status: 'error', message: replayErrorText(e) } })),
    );
  };

  const toggle = (replayId: string) => {
    if (openId === replayId) {
      setOpenId(null);
      return;
    }
    setOpenId(replayId);
    // 已经分析过（或正在分析）的不重复请求，失败的再点一次会重试
    const entry = replays[replayId];
    if (!entry || entry.status === 'error') load(replayId);
  };

  return (
    <section className="pstats pstats-recent" aria-label="最近对局">
      <header className="pstats-head">
        <h2>最近对局</h2>
        <p>点开某一场，才会请求服务器分析这场的回放（每场约需几秒）。回放过期后就无法再分析。</p>
      </header>
      <ol className="pstats-recent-list">
        {sorted.map((m, i) => {
          const result = matchResult(m.rank, m.mapId, gameCatalog.modes);
          const replayId = m.replayId || '';
          const open = !!replayId && openId === replayId;
          const entry = replayId ? replays[replayId] : undefined;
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
                <span className={`pstats-recent-result is-${result.outcome}`}>{result.label}</span>
                <span className="pstats-recent-toggle">{!replayId ? '无回放' : open ? '收起' : '单局复盘'}</span>
              </button>
              {open && (
                <div className="pstats-recent-detail">
                  {!entry || entry.status === 'loading' ? (
                    <p className="pstats-recent-status">正在分析回放…</p>
                  ) : entry.status === 'error' ? (
                    <p className="pstats-recent-status is-error">
                      {entry.message}
                      <button type="button" className="pstats-more" onClick={() => load(replayId)}>重试</button>
                    </p>
                  ) : (
                    <>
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
  );
}
