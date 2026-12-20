import { useMemo, useState, type ReactNode } from 'react';
import { characterName, gameCatalog, pickStaticEmoteAsset } from '../../shared/gameLibrary';
import { matchModeName } from '../../shared/matchRating';
import { careerWinRate, personalStats, type CareerSummary, type GroupStats, type StatsMatch } from '../../shared/personalStats';
import { GameImage } from './LibraryUI';
import './personal-stats.css';

/** 少于这么多场有结果的对局时，胜率只作参考 */
const SMALL_SAMPLE = 5;
const RECENT_COUNT = 10;
const HERO_PREVIEW = 6;

const pct = (v: number | null) => (v == null ? '—' : `${Math.round(v)}%`);
const rankText = (v: number | null) => (v == null ? '—' : v.toFixed(2));
const day = (t: number) => new Date(t < 1e12 ? t * 1000 : t).toLocaleDateString('zh-CN');

function WinRateBar({ value }: { value: number | null }) {
  return (
    <span className="pstats-bar" aria-hidden="true">
      <span style={{ width: `${value ?? 0}%` }} />
    </span>
  );
}

function GroupRow({ g, name, icon, showRank }: { g: GroupStats; name: string; icon?: ReactNode; showRank: boolean }) {
  const small = g.decided < SMALL_SAMPLE;
  return (
    <li className="pstats-row">
      {icon}
      <span className="pstats-row-name">
        <strong>{name}</strong>
        <small>
          {g.matches} 场{g.decided !== g.matches ? `（${g.matches - g.decided} 场结果未知）` : ''}
          {small && <em className="pstats-tag">样本少</em>}
        </small>
      </span>
      <span className="pstats-row-rate">
        <b>{pct(g.winRate)}</b>
        <WinRateBar value={g.winRate} />
      </span>
      {showRank && (
        <span className="pstats-row-rank" title="个人 PVP 平均名次，越小越好">
          {rankText(g.averagePvpRank)}
          <small>平均名次</small>
        </span>
      )}
    </li>
  );
}

type PanelProps = {
  records: readonly StatsMatch[] | undefined | null;
  sourceNote?: string;
  /** 为 true 时表示 records 只是最近几场（例如公开战绩接口），总胜率和近期胜率会是同一个数，面板会改用官方生涯数据 */
  recentOnly?: boolean;
  /** 官方生涯统计，只在 recentOnly 时使用 */
  career?: CareerSummary | null;
};

export function PersonalStatsPanel({ records, sourceNote, recentOnly = false, career }: PanelProps) {
  const [showAllHeroes, setShowAllHeroes] = useState(false);
  const stats = useMemo(() => (records?.length ? personalStats(records, gameCatalog.modes, RECENT_COUNT) : null), [records]);

  if (!stats) return null;

  const streak = stats.currentStreak;
  const trend =
    stats.recentWinRate == null || stats.winRate == null
      ? null
      : stats.recentWinRate - stats.winRate;
  const careerRate = recentOnly ? careerWinRate(career) : null;
  // 只有最近几场时：和官方生涯胜率比，比"总胜率 vs 最近胜率"有意义
  const careerTrend = careerRate == null || stats.winRate == null ? null : stats.winRate - careerRate;
  const trendText = (diff: number, base: string) =>
    Math.round(diff) === 0 ? `与${base}持平` : `比${base}${diff > 0 ? '高' : '低'} ${Math.abs(Math.round(diff))} 个百分点`;
  const heroes = showAllHeroes ? stats.byHero : stats.byHero.slice(0, HERO_PREVIEW);
  const rankEntries = Object.entries(stats.pvpRankCounts)
    .map(([rank, count]) => ({ rank: Number(rank), count }))
    .sort((a, b) => a.rank - b.rank);
  const rankTotal = rankEntries.reduce((n, r) => n + r.count, 0);
  // 一场 PVP 都没有时，「平均名次」一列全是「—」，干脆不显示
  const showRank = stats.averagePvpRank != null;

  return (
    <section className="pstats" aria-label="个人战绩分析">
      <header className="pstats-head">
        <div>
          <h2>战绩分析</h2>
          <p>
            基于 {stats.total} 场对局
            {stats.firstTime != null && stats.lastTime != null && ` · ${day(stats.firstTime)} – ${day(stats.lastTime)}`}
            {sourceNote && ` · ${sourceNote}`}
          </p>
          {recentOnly && (
            <p className="pstats-hint">
              公开战绩只提供最近 {stats.total} 场，下面的连胜和角色、模式表现都只统计这几场
              {careerRate != null && '；生涯胜率来自游戏官方统计'}。完整战绩可在星枢启动器的「对战记录」中查看。
            </p>
          )}
        </div>
      </header>

      <div className="pstats-cards">
        {recentOnly && careerRate != null ? (
          <div className="pstats-card">
            <span>生涯胜率</span>
            <strong>{pct(careerRate)}</strong>
            <small className={careerTrend == null ? '' : careerTrend >= 0 ? 'is-up' : 'is-down'}>
              最近 {stats.decided} 场 {pct(stats.winRate)}
              {careerTrend != null && `，${trendText(careerTrend, '生涯')}`}
            </small>
          </div>
        ) : (
          <div className="pstats-card">
            <span>{recentOnly ? `最近 ${stats.decided} 场胜率` : '总胜率'}</span>
            <strong>{pct(stats.winRate)}</strong>
            <small>{stats.wins} 胜 / {stats.decided} 场有结果</small>
          </div>
        )}
        <div className={`pstats-card ${streak ? `is-${streak.outcome}` : ''}`}>
          <span>当前状态</span>
          <strong>{streak ? `${streak.length} 连${streak.outcome === 'win' ? '胜' : '败'}` : '—'}</strong>
          <small>从最近一场往前数</small>
        </div>
        <div className="pstats-card">
          <span>最长连胜</span>
          <strong>{stats.longestWinStreak || '—'}</strong>
          <small>在这些对局里</small>
        </div>
        {!recentOnly && (
          <div className="pstats-card">
            <span>最近 {stats.recentForm.length} 场胜率</span>
            <strong>{pct(stats.recentWinRate)}</strong>
            <small className={trend == null ? '' : trend >= 0 ? 'is-up' : 'is-down'}>
              {trend == null ? '—' : trendText(trend, '总胜率')}
            </small>
          </div>
        )}
      </div>

      {stats.recentForm.length > 0 && (
        <div className="pstats-form">
          <span>最近走势（左旧右新）</span>
          <ol>
            {stats.recentForm.map((o, i) => (
              <li key={i} className={`is-${o}`} title={o === 'win' ? '胜' : '负'}>
                {o === 'win' ? '胜' : '负'}
              </li>
            ))}
          </ol>
        </div>
      )}

      <div className="pstats-grid">
        <div className="pstats-block">
          <h3>角色表现</h3>
          <ul className="pstats-list">
            {heroes.map(g => (
              <GroupRow
                key={g.id}
                g={g}
                showRank={showRank}
                name={characterName(g.id)}
                icon={<GameImage className="pstats-avatar" asset={pickStaticEmoteAsset(g.id, `pstats:${g.id}`)} name={characterName(g.id)} />}
              />
            ))}
          </ul>
          {stats.byHero.length > HERO_PREVIEW && (
            <button type="button" className="pstats-more" onClick={() => setShowAllHeroes(v => !v)}>
              {showAllHeroes ? '收起' : `展开全部 ${stats.byHero.length} 个角色`}
            </button>
          )}
        </div>

        <div className="pstats-side">
          <div className="pstats-block">
            <h3>模式表现</h3>
            <ul className="pstats-list">
              {stats.byMode.map(g => (
                <GroupRow key={g.id} g={g} showRank={showRank} name={matchModeName(g.id, gameCatalog.modes)} />
              ))}
            </ul>
          </div>

          {rankTotal > 0 && (
            <div className="pstats-block">
              <h3>个人 PVP 名次分布</h3>
              <ul className="pstats-ranks">
                {rankEntries.map(r => (
                  <li key={r.rank} className={r.rank === 1 ? 'is-first' : ''}>
                    <span>第 {r.rank} 名</span>
                    <span className="pstats-bar">
                      <span style={{ width: `${(r.count / rankTotal) * 100}%` }} />
                    </span>
                    <b>{r.count} 场</b>
                  </li>
                ))}
              </ul>
            </div>
          )}
        </div>
      </div>

      <p className="pstats-note">
        PVE 按通关结果统计。个人 PVP 第一名算胜，平均名次只统计个人 PVP。组队竞技、新手、对战练习和单人对战不计入胜率。少于 {SMALL_SAMPLE} 场有结果的角色或模式标为「样本少」，胜率仅供参考。
      </p>
    </section>
  );
}
