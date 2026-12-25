import React, { useMemo, useState } from 'react';
import { ArrowUpRight, Coins, Cpu, Crosshair, Flag, HandCoins, HeartPulse, ListChecks, Sparkles, Swords, TrendingUp } from 'lucide-react';
import type {
  ReplayAnalysisReport,
  ReplayRoundTrendPlayerStats,
} from '../../../shared/webCloudClient';
import { GameImage } from '../LibraryUI';
import { ReplayHeldChips } from './ReplayHeldChips';
import { hasCompleteRoster, replayMissions } from '../../../shared/replayEvidence';
import { recordedTransfers, replayEventTargets, transferParticipants, transferSummaryNotice } from './replayNavigation';
import { analyzeReplayTransfers } from './replayTransfers';
import { chartTooltipPosition, roundChartLayout, trendPath } from './replayCharts';
import { trendCounter, trendGains } from './replayCounters';
import { formatPre6Counts, formatPre6Rate, individualRank, pre6Rate, rerollSummary } from './replayExports';
import { replayReview, reviewText } from './replayReview';
import {
  bossContribution, bossFinisher, contributionStats, economyNet, economyTotals, formatBossDamage, missionProgress, opportunityStatus,
  recordedOpportunities, replayOverview, trendReading,
} from './replayOverview';
import {
  formatInt,
  formatRatio,
  formatSignedInt,
  heroDisplayName,
  heroImageKey,
  playerSeatColor,
  replayActor,
} from './replayShared';

const reviewIcons = {
  mission: Flag, taskMonsterDamage: Crosshair, bossDamage: Swords, treatmentScore: HeartPulse,
  transferOut: Coins, support: HandCoins, contest: TrendingUp,
};

type TrendMetric = keyof ReplayRoundTrendPlayerStats;
type EconomySortKey =
  | 'slot'
  | 'totalDamage'
  | 'netEconomy'
  | 'totalGold'
  | 'starSpend'
  | 'conversionRatio'
  | 'movePoint'
  | 'pre6Willingness';

const TREND_METRICS: Array<{ key: TrendMetric; label: string }> = [
  { key: 'totalDamage', label: '输出伤害' },
  { key: 'killCount', label: '击倒数' },
  { key: 'totalGold', label: '累计星币' },
  { key: 'movePoint', label: '移动点数' },
  { key: 'totalInjured', label: '承受伤害' },
  { key: 'totalDie', label: '倒下次数' },
];

export interface ReplayOverviewTabsProps {
  report: ReplayAnalysisReport;
  onSwitchTab: (tab: 'overview' | 'board' | 'chips' | 'report' | 'export') => void;
  onJumpToStep: (stepIndex: number) => void;
}

export const ReplayOverviewTabs: React.FC<ReplayOverviewTabsProps> = ({
  report,
  onSwitchTab,
  onJumpToStep,
}) => {
  const [transferView, setTransferView] = useState<'actual' | 'opportunities'>('actual');
  const [transferPlayerFilter, setTransferPlayerFilter] = useState<string>('all');
  const [transferRoundFilter, setTransferRoundFilter] = useState<string>('all');
  const [trendMetric, setTrendMetric] = useState<TrendMetric>('totalDamage');
  const [ecoSortKey, setEcoSortKey] = useState<EconomySortKey>('slot');
  const [ecoSortDir, setEcoSortDir] = useState<'asc' | 'desc'>('asc');
  const targets = useMemo(() => replayEventTargets(report), [report]);

  const complete = hasCompleteRoster(report);
  const overview = useMemo(() => replayOverview(report.meta.modeId, report.players, complete), [report, complete]);
  const missions = replayMissions(report);
  const finisher = bossFinisher(report);
  const observations = useMemo(() => replayReview(report), [report]);

  const sortedEconomyPlayers = useMemo(() => {
    const list = [...report.players];
    list.sort((a, b) => {
      const av = ecoSortKey === 'pre6Willingness' ? pre6Rate(a, report.meta.rounds) : a[ecoSortKey];
      const bv = ecoSortKey === 'pre6Willingness' ? pre6Rate(b, report.meta.rounds) : b[ecoSortKey];
      if (av === bv || (av == null && bv == null)) return a.slot - b.slot;
      if (av == null) return 1;
      if (bv == null) return -1;
      return ecoSortDir === 'asc' ? av - bv : bv - av;
    });
    return list;
  }, [report.players, report.meta.rounds, ecoSortKey, ecoSortDir]);

  const toggleEcoSort = (key: EconomySortKey) => {
    if (ecoSortKey === key) {
      setEcoSortDir((d) => (d === 'desc' ? 'asc' : 'desc'));
    } else {
      setEcoSortKey(key);
      setEcoSortDir(key === 'slot' ? 'asc' : 'desc');
    }
  };

  const ecoArrow = (key: EconomySortKey) => {
    if (ecoSortKey !== key) return '↕';
    return ecoSortDir === 'desc' ? '▼' : '▲';
  };

  const rerolls = useMemo(() => rerollSummary(report.chipEvents), [report.chipEvents]);
  const roundsList = useMemo(
    () => Array.from({ length: Math.max(0, report.meta.rounds) }, (_, i) => i + 1),
    [report.meta.rounds],
  );

  const transfers = useMemo(() => recordedTransfers(report), [report]);
  const participants = useMemo(() => transferParticipants(report), [report]);
  const summaryNotice = transferSummaryNotice(report.transferSummary, transfers);
  const { roles, reviews, best, incompletePayments } = useMemo(() => analyzeReplayTransfers(report), [report]);
  const filteredTransfers = useMemo(() => {
    return transfers.rows.filter((t) => {
      if (
        transferPlayerFilter !== 'all' &&
        t.fromPid !== transferPlayerFilter &&
        t.toPid !== transferPlayerFilter
      ) {
        return false;
      }
      if (transferRoundFilter !== 'all' && String(t.round) !== transferRoundFilter) {
        return false;
      }
      return true;
    });
  }, [transfers, transferPlayerFilter, transferRoundFilter]);

  const opportunityCounts = useMemo(() => recordedOpportunities(report.transferSummary, report.meta.rounds), [report]);
  const filteredOpportunities = useMemo(() => {
    return opportunityCounts.rows.filter((o) => {
      if (transferPlayerFilter !== 'all' && o.pid !== transferPlayerFilter) return false;
      if (transferRoundFilter !== 'all' && String(o.round) !== transferRoundFilter) return false;
      return true;
    });
  }, [opportunityCounts, transferPlayerFilter, transferRoundFilter]);

  const totals = useMemo(() => economyTotals(report), [report]);

  const scrollToSection = (id: string) => {
    const el = document.getElementById(id);
    if (el) el.scrollIntoView({ behavior: 'smooth', block: 'start' });
  };

  return (
    <div style={{ display: 'grid', gap: 18 }}>
      <div className="replay-kpi-grid">
        <button
          type="button"
          className="replay-kpi-card"
          onClick={() => onSwitchTab('chips')}
        >
          <strong>
            <span>筹码选择</span>
            <Cpu size={15} color="#10b981" />
          </strong>
          <span>
            {report.chipEvents.length} 条记录 · {rerolls}
          </span>
        </button>

        <button
          type="button"
          className="replay-kpi-card"
          onClick={() => scrollToSection('replay-transfers-section')}
        >
          <strong>
            <span>
              {overview.transfers} <em style={{ fontStyle: 'normal', color: '#10b981' }}>已记录 {formatInt(transfers.count)} 笔</em>
            </span>
            <Coins size={15} color="#f59e0b" />
          </strong>
          <span>
            合计 {formatInt(transfers.total)} 星币 · 未到店 {opportunityCounts.missed}
          </span>
        </button>

        <button
          type="button"
          className="replay-kpi-card"
          onClick={() => scrollToSection('replay-economy-section')}
        >
          <strong>
            <span>逐轮经济</span>
            <TrendingUp size={15} color="#3b82f6" />
          </strong>
          <span>{overview.economy}</span>
        </button>

        <button
          type="button"
          className="replay-kpi-card"
          onClick={() => onSwitchTab('board')}
        >
          <strong>
            <span>
              对局事件 <em style={{ fontStyle: 'normal', color: '#8b5cf6' }}>{report.steps.length} 步</em>
            </span>
            <Flag size={15} color="#8b5cf6" />
          </strong>
          <span>点击进入逐轮棋盘与实时手牌回放 ↗</span>
        </button>
      </div>

      <section aria-label={overview.heading}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 8, marginBottom: 10 }}>
          <h3 style={{ fontSize: 16, margin: 0 }}>{overview.heading}</h3>
          {overview.summary && <span style={{ fontSize: 12, color: 'var(--text-secondary)' }}>{overview.summary}</span>}
        </div>
        <div className="replay-combat-grid">
          {report.players.map((p, idx) => {
            const color = playerSeatColor(p, idx + 1);
            const rank = individualRank(report, p);
            const boss = bossContribution(p.bossDamage, overview.bossTotal);
            return (
              <article key={p.id} className="replay-player-card">
                <div className="replay-player-stripe" style={{ background: color }} />
                <div className="replay-player-head">
                  <div className="replay-avatar">
                    <GameImage asset={heroImageKey(p.heroId, `overview:${p.id}`)} name={heroDisplayName(p)} className="portrait" />
                  </div>
                  <div style={{ minWidth: 0, flex: 1 }}>
                    <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 6 }}>
                      <strong style={{ fontSize: 15, whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' }}>
                        {heroDisplayName(p)}
                      </strong>
                      <span style={{ fontSize: 12, fontWeight: 700, color }}>{p.label}</span>
                    </div>
                    <div style={{ fontSize: 12, color: 'var(--text-secondary)', whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' }}>
                      {rank != null && <strong style={{ color }}>第 {rank} 名 · </strong>}
                      {p.level != null && <>Lv.{p.level} · </>}{p.nick}
                    </div>
                  </div>
                </div>

                <div>
                  {overview.cooperative ? (
                    <div className="replay-mini-stats">
                      {contributionStats(p).map(stat => (
                        <div key={stat.label}>
                          <span>{stat.label}</span>
                          <strong>{stat.value}</strong>
                        </div>
                      ))}
                    </div>
                  ) : <div className="replay-big-metric">{formatInt(p.totalDamage)}</div>}
                  <div className="replay-damage-breakdown" style={{ marginTop: 6 }}>
                    <span>
                      {!overview.cooperative && '输出伤害 · '}有效伤害 {formatInt(p.realDamage)}
                      {overview.mode === 'pvp' && <> · 净经济 {formatSignedInt(p.netEconomy)}</>}
                    </span>
                    {(overview.mode !== 'pvp' || p.taskMonsterDamage > 0) && <span>任务怪 {formatInt(p.taskMonsterDamage)}</span>}
                    {p.chipDamage != null && Number.isSafeInteger(p.chipDamage) && p.chipDamage > 0 && (
                      <span
                        title={
                          p.chipDamageDetails?.length
                            ? p.chipDamageDetails.map(d => `${d.name} ${formatInt(d.damage)}`).join(' · ')
                            : undefined
                        }
                      >
                        筹码 {formatInt(p.chipDamage)}
                      </span>
                    )}
                    {!boss && (overview.mode !== 'pvp' || p.bossDamage > 0) && <span>Boss {formatBossDamage(p.bossDamage)}</span>}
                    {p === finisher && <span className="replay-badge gold">Boss 最后一击</span>}
                  </div>
                  {boss && (
                    <div className="replay-boss-share" title={`个人 ${formatInt(p.bossDamage)} 点 / 全队 ${formatInt(overview.bossTotal)} 点`}>
                      <div>
                        <span>BOSS 伤害贡献</span>
                        <span>{formatInt(p.bossDamage)} 点 <strong>{boss.label}</strong></span>
                      </div>
                      <div className="replay-boss-track" aria-hidden="true">
                        <span style={{ width: boss.percent + '%', backgroundColor: color }} />
                      </div>
                    </div>
                  )}
                </div>

                <div className="replay-mini-stats">
                  <div>
                    <span>击倒</span>
                    <strong>{formatInt(p.killCount)}</strong>
                  </div>
                  <div>
                    <span>倒下</span>
                    <strong>{formatInt(p.totalDie)}</strong>
                  </div>
                  <div>
                    <span>{overview.cooperative ? '收到星币' : '结算治疗'}</span>
                    <strong>{formatInt(overview.cooperative ? p.transferIn : p.treatmentScore)}</strong>
                  </div>
                </div>

                <ReplayHeldChips key={report.replayId} relics={p.relics} seat={p.label} />
              </article>
            );
          })}
        </div>
      </section>

      <section id="replay-transfers-section" className="panel" style={{ display: 'grid', gap: 14 }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', gap: 12, flexWrap: 'wrap', alignItems: 'center' }}>
          <div>
            <h3 style={{ fontSize: 17, margin: 0 }}>{overview.transfers}</h3>
            <p style={{ fontSize: 12.5, color: 'var(--text-secondary)', margin: '4px 0 0' }}>
              点击记录回看 · 明细共 <strong>{formatInt(transfers.count)}</strong> 笔 · 合计{' '}
              <strong>{formatInt(transfers.total)}</strong> 星币 · 可到店但未去{' '}
              <strong>{opportunityCounts.missed}</strong>
              {transfers.omitted > 0 && <> · 另有 {transfers.omitted} 条记录无法核实，未计入实际转账</>}
              {transfers.duplicates && <> · 已合并 {transfers.duplicates} 条重复记录</>}
            </p>
            {summaryNotice && <p className="replay-transfer-hint">{summaryNotice}</p>}
            {opportunityCounts.incomplete && <p className="replay-transfer-hint">部分到店记录缺失或相互矛盾，机会统计仅列可核实的明细。</p>}
          </div>
          <div className="replay-pill-tabs">
            <button
              type="button"
              className={`replay-pill-tab${transferView === 'actual' ? ' active' : ''}`}
              onClick={() => setTransferView('actual')}
            >
              实际转账 {transfers.rows.length} 笔
            </button>
            <button
              type="button"
              className={`replay-pill-tab${transferView === 'opportunities' ? ' active' : ''}`}
              onClick={() => setTransferView('opportunities')}
            >
              转账机会 {opportunityCounts.total}
            </button>
          </div>
        </div>

        {roles.size > 0 && (
          <p className="replay-transfer-hint">
            根据筹码倾向、角色技能和本局表现推测分工，仅供参考。点开定位可查看依据。
          </p>
        )}
        <div className="replay-combat-grid">
          {report.players.map((p, idx) => {
            const color = playerSeatColor(p, idx + 1);
            const role = roles.get(p.id);
            return (
              <div
                key={`pre6-${p.id}`}
                className="replay-transfer-player"
                style={{
                  border: '1px solid var(--border-color)',
                  borderRadius: 11,
                  padding: '12px 14px',
                  background: 'var(--bg-input)',
                  display: 'grid',
                  gap: 6,
                }}
              >
                <div style={{ fontWeight: 700, color, fontSize: 13.5 }}>
                  {p.label} {heroDisplayName(p)}
                </div>
                <div style={{ fontSize: 12, color: 'var(--text-secondary)', borderBottom: '1px solid var(--border-color)', paddingBottom: 6 }}>
                  转出 {formatInt(p.transferOut)} · 收到 {formatInt(p.transferIn)}
                </div>
                <div style={{ display: 'flex', alignItems: 'baseline', justifyContent: 'space-between', gap: 8 }}>
                  <span style={{ fontSize: 12, color: 'var(--text-secondary)' }}>前 6 轮代付率</span>
                  <strong style={{ fontSize: 20 }}>{formatPre6Rate(p, report.meta.rounds)}</strong>
                </div>
                <div style={{ fontSize: 11.5, color: 'var(--text-secondary)' }}>
                  {formatPre6Counts(p, report.meta.rounds)}
                </div>
                <div style={{ fontSize: 11.5, color: 'var(--text-muted)' }}>
                  可到店但未去 · {p.missedShopRounds.length > 0 ? p.missedShopRounds.map((r) => `第 ${r} 轮`).join('、') : '无'}
                </div>
                {role && (
                  <details className="replay-transfer-role">
                    <summary>{role.label !== '定位待定' && '推测定位 · '}<strong>{role.label}</strong></summary>
                    {role.reason}
                    {role.weights && (
                      <div className="replay-role-weights" aria-label="角色筹码倾向分">
                        <span>攻击 {role.weights.attack}</span>
                        <span>卡牌 {role.weights.card}</span>
                        <span>辅助 {role.weights.support}</span>
                        <span>坦克 {role.weights.tank}</span>
                      </div>
                    )}
                  </details>
                )}
              </div>
            );
          })}
        </div>

        <p style={{ fontSize: 11.5, color: 'var(--text-muted)', margin: 0 }}>
          全局机会按人次统计，同一轮可有多人获得机会。个人前 6 轮代付率按代付轮数除以机会轮数计算。持有星币且按掷骰可到达商店的轮次也会计入机会。
        </p>

        {transferView === 'actual' && incompletePayments && (
          <p className="replay-transfer-hint">部分转账记录缺失或与回放无法核对。</p>
        )}
        {transferView === 'actual' && best?.funding && (
          <div className="replay-funding">
            <div>
              <strong><Sparkles size={15} aria-hidden="true" /> 全局升星支援 · {replayActor(best.from, report.players)}</strong>
              <p className="replay-transfer-hint">{best.funding.detail}</p>
            </div>
            <div className="replay-funding-jumps">
              {Array.from(best.funding.items, ([t, { play, stars, round }]) => (
                <button key={play.target.position} type="button" className="btn btn-sm"
                  title={`回看第 ${play.target.position + 1} 步的代付 · ${replayActor(play.to, report.players)} 在第 ${round} 轮升到 ${stars} 星`}
                  onClick={() => onJumpToStep(play.target.position)}>
                  第 {t.round} 轮 · 第 {play.target.position + 1} 步 <ArrowUpRight size={13} aria-hidden="true" />
                </button>
              ))}
            </div>
          </div>
        )}

        <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap', alignItems: 'center' }}>
          <label style={{ fontSize: 12.5, display: 'inline-flex', alignItems: 'center', gap: 6 }}>
            <span style={{ color: 'var(--text-secondary)' }}>相关玩家</span>
            <select
              className="replay-select"
              value={transferPlayerFilter}
              onChange={(e) => setTransferPlayerFilter(e.target.value)}
            >
              <option value="all">全部玩家</option>
              {Array.from(participants, ([id, player]) => (
                <option key={id} value={id}>{player.name}</option>
              ))}
            </select>
          </label>
          <label style={{ fontSize: 12.5, display: 'inline-flex', alignItems: 'center', gap: 6 }}>
            <span style={{ color: 'var(--text-secondary)' }}>轮次</span>
            <select
              className="replay-select"
              value={transferRoundFilter}
              onChange={(e) => setTransferRoundFilter(e.target.value)}
            >
              <option value="all">全部轮次</option>
              {roundsList.map((r) => (
                <option key={r} value={String(r)}>
                  第 {r} 轮
                </option>
              ))}
            </select>
          </label>
        </div>

        {transferView === 'actual' ? (
          filteredTransfers.length === 0 ? (
            <div style={{ fontSize: 13, color: 'var(--text-secondary)', padding: '12px 0' }}>
              当前筛选条件下暂无转账记录。
            </div>
          ) : (
            <div className="replay-transfer-list">
              {filteredTransfers.map((t, idx) => {
                const from = participants.get(t.fromPid);
                const to = participants.get(t.toPid);
                const target = targets.get(t);
                const review = reviews.get(t);
                const featured = best?.funding ? best.funding.items.has(t) : best?.event === t;
                return (
                  <div key={`${t.index}-${t.stepIndex}-${idx}`} className={`replay-transfer-row${featured ? ' is-featured' : ''}`}>
                    <div>
                      <strong style={{ display: 'block' }}>第 {t.round} 轮</strong>
                      <span style={{ fontSize: 11.5, color: 'var(--text-secondary)' }}>{t.source}</span>
                    </div>
                    <div style={{ display: 'flex', alignItems: 'center', gap: 6, flexWrap: 'wrap' }}>
                      <span style={{ fontWeight: 700, color: from?.color }}>
                        {from?.name ?? '未列名玩家'}
                      </span>
                      <span style={{ color: 'var(--text-muted)' }}>→</span>
                      <span style={{ fontWeight: 700, color: to?.color }}>
                        {to?.name ?? '未列名玩家'}
                      </span>
                    </div>
                    <strong style={{ color: '#d97706', fontSize: 15 }}>
                      {t.amount} <small style={{ fontWeight: 500 }}>星币</small>
                    </strong>
                    {target ? (
                      <button type="button" className="btn btn-sm" onClick={() => onJumpToStep(target.position)}>
                        <span>{target.precision === 'step' ? '回看' : '查看本轮'}</span>
                        <ArrowUpRight size={13} />
                      </button>
                    ) : <span />}
                    {review && (
                      <div className={`replay-transfer-review${review.positive ? ' is-positive' : ''}`}>
                        {featured && (
                          <span className="replay-badge">
                            <Sparkles size={12} aria-hidden="true" /> {best?.funding ? '支援片段' : '本局精选'}
                          </span>
                        )}
                        <strong>{review.title}</strong>{' '}{review.reason}
                      </div>
                    )}
                  </div>
                );
              })}
            </div>
          )
        ) : filteredOpportunities.length === 0 ? (
          <div style={{ fontSize: 13, color: 'var(--text-secondary)', padding: '12px 0' }}>
            当前筛选条件下暂无转账机会统计。
          </div>
        ) : (
          <div className="replay-transfer-list">
            {filteredOpportunities.map((o, idx) => {
              const target = targets.get(o);
              return (
                <div key={`${o.round}-${o.pid}-${idx}`} className="replay-transfer-row">
                  <div>
                    <strong style={{ display: 'block' }}>第 {o.round} 轮</strong>
                    <span style={{ fontSize: 11.5, color: 'var(--text-secondary)' }}>
                      {o.isRemote ? '远程商店' : '骰 ' + formatInt(o.roll)} · 携 {formatInt(o.gold)} 星币
                    </span>
                  </div>
                  <div>
                    <strong>
                      {participants.get(o.pid)?.name ?? '未列名玩家'}
                    </strong>
                    <div style={{ fontSize: 11.5, color: 'var(--text-secondary)' }}>
                      可达商店格：{o.reachableShops.length > 0 ? o.reachableShops.join(', ') : o.isRemote ? '远程' : '无'}
                    </div>
                  </div>
                  <div>
                    <span className={`replay-badge ${o.paid && !o.missedShop ? 'ok' : 'info'}`}>
                      {opportunityStatus(o)}
                    </span>
                  </div>
                  {target ? (
                    <button type="button" className="btn btn-sm" onClick={() => onJumpToStep(target.position)}>
                      <span>{target.precision === 'step' ? '回看' : '查看本轮'}</span>
                      <ArrowUpRight size={13} />
                    </button>
                  ) : (
                    <span />
                  )}
                </div>
              );
            })}
          </div>
        )}
      </section>

      {(overview.mode !== 'pvp' || missions.length > 0) && (
        <section className="panel" style={{ display: 'grid', gap: 12 }}>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <ListChecks size={17} color="#10b981" />
            <h3 style={{ fontSize: 17, margin: 0 }}>{overview.cooperative && complete ? '团队任务与伤害贡献' : '地图任务与任务怪伤害'}</h3>
          </div>
          {missions.length === 0 ? (
            <p style={{ fontSize: 13, color: 'var(--text-secondary)', margin: 0 }}>本局未记录到地图任务事件。</p>
          ) : (
            <div style={{ display: 'grid', gap: 10 }}>
              {missions.map((m, idx) => {
                const { status, completed, percent } = missionProgress(m, report.meta.rounds);
                return (
                  <div
                    key={`${m.id}-${idx}`}
                    style={{
                      border: '1px solid var(--border-color)',
                      borderRadius: 11,
                      padding: '12px 14px',
                      background: 'var(--bg-input)',
                      display: 'grid',
                      gap: 8,
                    }}
                  >
                    <div style={{ display: 'flex', justifyContent: 'space-between', gap: 10, flexWrap: 'wrap', alignItems: 'center' }}>
                      <strong style={{ fontSize: 14 }}>{m.title}</strong>
                      <div style={{ display: 'flex', gap: 8, alignItems: 'center', fontSize: 12 }}>
                        <span style={{ color: 'var(--text-secondary)' }}>{status}</span>
                        <span className={`replay-badge ${completed ? 'ok' : 'info'}`}>
                          {completed && percent == null ? '已完成' : <>{formatInt(m.progress)}/{formatInt(m.total)}{percent != null && ` (${percent}%)`}</>}
                        </span>
                      </div>
                    </div>
                    {percent != null && (
                      <div style={{ height: 6, borderRadius: 999, background: 'var(--border-color)', overflow: 'hidden' }}>
                        <div style={{ height: '100%', width: `${percent}%`, background: completed ? '#10b981' : '#3b82f6' }} />
                      </div>
                    )}
                    {report.players.some(p => m.damageByPlayer?.[p.id] != null) && (
                      <div style={{ display: 'flex', gap: 12, flexWrap: 'wrap', fontSize: 12 }}>
                        {report.players.map(p => (
                          <span key={p.id} style={{ color: 'var(--text-secondary)' }}>
                            <strong style={{ color: playerSeatColor(p) }}>{p.label}</strong> {heroDisplayName(p)} · 伤害{' '}
                            <strong>{formatInt(m.damageByPlayer?.[p.id])}</strong>
                          </span>
                        ))}
                      </div>
                    )}
                  </div>
                );
              })}
            </div>
          )}
        </section>
      )}

      <div className="replay-trends-grid">
        <section className="panel" style={{ display: 'grid', gap: 12 }}>
          <div style={{ display: 'flex', justifyContent: 'space-between', gap: 10, flexWrap: 'wrap', alignItems: 'center' }}>
            <h3 style={{ fontSize: 17, margin: 0 }}>逐轮走势 · 累计值</h3>
            <div className="replay-pill-tabs">
              {TREND_METRICS.map((opt) => (
                <button
                  key={opt.key}
                  type="button"
                  className={`replay-pill-tab${trendMetric === opt.key ? ' active' : ''}`}
                  onClick={() => setTrendMetric(opt.key)}
                >
                  {opt.label}
                </button>
              ))}
            </div>
          </div>
          <RoundTrendsSvg report={report} metric={trendMetric} />
        </section>

        <section className="panel" style={{ display: 'grid', gap: 10, alignContent: 'start' }}>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <Sparkles size={16} color="#10b981" />
            <h3 style={{ fontSize: 17, margin: 0 }}>{overview.analysis}</h3>
          </div>
          {observations.length === 0 ? (
            <p style={{ fontSize: 13, color: 'var(--text-secondary)', margin: 0 }}>暂无自动摘要。</p>
          ) : overview.cooperative && complete ? (
            <ul className="replay-coop-review">
              {observations.map(item => {
                const Icon = reviewIcons[item.kind];
                return <li key={item.kind} className={'is-' + item.kind}>
                  <span className="replay-review-icon"><Icon size={16} aria-hidden="true" /></span>
                  <div>
                    <strong>{item.heading}</strong>
                    {item.detail && <p>{item.detail}</p>}
                  </div>
                </li>;
              })}
            </ul>
          ) : (
            <ul style={{ margin: 0, paddingLeft: 18, display: 'grid', gap: 8, fontSize: 13, lineHeight: 1.6 }}>
              {observations.map((h, i) => (
                <li key={i}>{reviewText(h)}</li>
              ))}
            </ul>
          )}
        </section>
      </div>

      <section id="replay-economy-section" className="panel" style={{ display: 'grid', gap: 12 }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', gap: 10, flexWrap: 'wrap', alignItems: 'center' }}>
          <div>
            <h3 style={{ fontSize: 17, margin: 0 }}>逐轮经济统计</h3>
            <p style={{ fontSize: 12, color: 'var(--text-secondary)', margin: '4px 0 0' }}>
              {!complete && '已记录成员 · '}开局星币 {totals.opening} · 正式轮净经济 {totals.net}
              {totals.coverage && '（' + totals.coverage + '）'}
              <br />
              打怪 {totals.monster} · 转账收入 {totals.transfer} · 筹码 {totals.chip} ·
              其他 {totals.other} · 流出 {totals.out}
            </p>
          </div>
        </div>
        <RoundEconomySvg report={report} rows={totals.rows} />
      </section>

      <section className="panel" style={{ display: 'grid', gap: 12 }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
          <h3 style={{ fontSize: 17, margin: 0 }}>{overview.ledger}</h3>
          <span style={{ fontSize: 11.5, color: 'var(--text-muted)' }}>点击表头可排序 · 正负经济已标明符号</span>
        </div>
        <div className="replay-table-wrap">
          <table className="replay-table">
            <thead>
              <tr>
                <th>
                  <button type="button" className="replay-sort-btn" onClick={() => toggleEcoSort('slot')}>
                    席位 <span>{ecoArrow('slot')}</span>
                  </button>
                </th>
                <th>角色</th>
                <th className="num">
                  <button type="button" className="replay-sort-btn" onClick={() => toggleEcoSort('totalDamage')}>
                    输出伤害 / 有效 <span>{ecoArrow('totalDamage')}</span>
                  </button>
                </th>
                <th className="num">
                  <button type="button" className="replay-sort-btn" onClick={() => toggleEcoSort('netEconomy')}>
                    净经济 <span>{ecoArrow('netEconomy')}</span>
                  </button>
                </th>
                <th className="num">
                  <button type="button" className="replay-sort-btn" onClick={() => toggleEcoSort('totalGold')}>
                    累计星币 <span>{ecoArrow('totalGold')}</span>
                  </button>
                </th>
                <th className="num">
                  <button type="button" className="replay-sort-btn" onClick={() => toggleEcoSort('starSpend')}>
                    升星花费 <span>{ecoArrow('starSpend')}</span>
                  </button>
                </th>
                <th className="num">转出 / 收到</th>
                <th className="num">
                  <button type="button" className="replay-sort-btn" onClick={() => toggleEcoSort('conversionRatio')}>
                    转化比 <span>{ecoArrow('conversionRatio')}</span>
                  </button>
                </th>
                <th className="num">
                  <button type="button" className="replay-sort-btn" onClick={() => toggleEcoSort('movePoint')}>
                    行动点 <span>{ecoArrow('movePoint')}</span>
                  </button>
                </th>
                <th className="num">
                  <button type="button" className="replay-sort-btn" onClick={() => toggleEcoSort('pre6Willingness')}>
                    前 6 轮代付率 <span>{ecoArrow('pre6Willingness')}</span>
                  </button>
                </th>
              </tr>
            </thead>
            <tbody>
              {sortedEconomyPlayers.map((p) => (
                <tr key={`row-${p.id}`}>
                  <td>
                    <strong style={{ color: playerSeatColor(p) }}>{p.label}</strong>
                  </td>
                  <td>
                    <div style={{ display: 'flex', alignItems: 'center', gap: 6, flexWrap: 'wrap' }}>
                      <strong>{heroDisplayName(p)}</strong>
                    </div>
                    <div style={{ fontSize: 11, color: 'var(--text-secondary)' }}>{p.nick}</div>
                  </td>
                  <td className="num">
                    <strong>{formatInt(p.totalDamage)}</strong> /{' '}
                    <span style={{ color: 'var(--text-secondary)' }}>{formatInt(p.realDamage)}</span>
                  </td>
                  <td className="num">
                    <strong className={p.netEconomy > 0 ? 'eco-pos' : p.netEconomy < 0 ? 'eco-neg' : undefined}>
                      {formatSignedInt(p.netEconomy)}
                    </strong>
                  </td>
                  <td className="num">{formatInt(p.totalGold)}</td>
                  <td className="num">{formatInt(p.starSpend)}</td>
                  <td className="num">
                    {formatInt(p.transferOut)} / {formatInt(p.transferIn)}
                  </td>
                  <td className="num">{formatRatio(p.conversionRatio)}</td>
                  <td className="num">{formatInt(p.movePoint)}</td>
                  <td className="num">{formatPre6Rate(p, report.meta.rounds)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </section>
    </div>
  );
};

const ReplayPlayerLegend: React.FC<{
  players: ReplayAnalysisReport['players'];
  activePlayerId: string | null;
  onSelect: (pid: string | null) => void;
}> = ({ players, activePlayerId, onSelect }) => (
  <div className="replay-legend-row" role="group" aria-label="按角色高亮或筛选图表">
    {players.map((p) => {
      const selected = activePlayerId === p.id;
      const dimmed = activePlayerId !== null && !selected;
      return (
        <button
          key={p.id}
          type="button"
          className={`replay-legend-btn${selected ? ' is-selected' : ''}${dimmed ? ' is-dimmed' : ''}`}
          aria-pressed={selected}
          onClick={() => onSelect(selected ? null : p.id)}
          title={selected ? '再次点击恢复全部角色' : '点击突出显示该角色'}
        >
          <span className="replay-legend-dot" style={{ background: playerSeatColor(p) }} />
          <span>
            {p.label} {heroDisplayName(p)}
          </span>
        </button>
      );
    })}
    {activePlayerId !== null && (
      <button type="button" className="replay-legend-reset" onClick={() => onSelect(null)}>
        显示全部
      </button>
    )}
  </div>
);

function useRoundInspection() {
  const stage = React.useRef<HTMLDivElement>(null);
  const scroller = React.useRef<HTMLDivElement>(null);
  const [active, setActive] = useState<{ index: number; style: React.CSSProperties; scrollLeft: number } | null>(null);
  const clear = () => setActive(null);
  const hit = (index: number) => {
    const show = (event: React.PointerEvent<SVGRectElement>) => {
      if (!stage.current || !scroller.current) return;
      const style = chartTooltipPosition(stage.current.getBoundingClientRect(), event.currentTarget.getBoundingClientRect());
      setActive({ index, style, scrollLeft: scroller.current.scrollLeft });
    };
    // Touch can synthesize mouse enter followed by a click. Handle only the
    // original pointer so the initial tap does not immediately hide the tip.
    return {
      onPointerEnter(event: React.PointerEvent<SVGRectElement>) {
        if (event.pointerType === 'mouse') show(event);
      },
      onPointerDown(event: React.PointerEvent<SVGRectElement>) {
        if (event.pointerType === 'mouse') return;
        if (active?.index === index) clear();
        else show(event);
      },
    };
  };
  const stageProps = {
    ref: stage,
    onPointerLeave(event: React.PointerEvent<HTMLDivElement>) {
      if (event.pointerType === 'mouse') clear();
    },
  };
  const scrollProps = {
    ref: scroller,
    onScroll(event: React.UIEvent<HTMLDivElement>) {
      // A scroll notification can arrive after a tap at the new position.
      const { scrollLeft } = event.currentTarget;
      setActive(prev => prev?.scrollLeft === scrollLeft ? prev : null);
    },
  };
  return { hoveredIdx: active?.index, style: active?.style, stageProps, hit, scrollProps };
}

const RoundTrendsSvg: React.FC<{ report: ReplayAnalysisReport; metric: TrendMetric }> = ({
  report,
  metric,
}) => {
  const rows = report.roundTrends || [];
  const gains = useMemo(() => trendGains(rows, report.players, metric), [rows, report.players, metric]);
  const { hoveredIdx, style, stageProps, hit, scrollProps } = useRoundInspection();
  const [focusedPid, setFocusedPid] = useState<string | null>(null);

  if (rows.length === 0) {
    return <p style={{ fontSize: 13, color: 'var(--text-secondary)' }}>暂无逐轮数据。</p>;
  }

  let maxVal = 1;
  for (const r of rows) {
    for (const p of report.players) {
      const val = trendCounter(r, p, metric);
      if (val != null && val > maxVal) maxVal = val;
    }
  }

  const { width: w, minWidth, left: padL, right: padR } =
    roundChartLayout(rows.length, rows[rows.length - 1].round);
  const h = 236;
  const padT = 18;
  const padB = 30;
  const innerW = w - padL - padR;
  const innerH = h - padT - padB;
  const xFor = (idx: number) =>
    rows.length <= 1 ? padL + innerW / 2 : padL + (idx / (rows.length - 1)) * innerW;
  const yFor = (val: number) => padT + innerH - (Math.max(0, val) / maxVal) * innerH;
  const colHalf = rows.length <= 1 ? innerW / 2 : innerW / Math.max(1, rows.length - 1) / 2;

  const activeRow = hoveredIdx != null ? rows[hoveredIdx] : null;
  const activeX = hoveredIdx != null ? xFor(hoveredIdx) : 0;
  const orderedPlayers = [...report.players].sort((a, b) => {
    if (a.id === focusedPid) return 1;
    if (b.id === focusedPid) return -1;
    return a.slot - b.slot;
  });

  return (
    <div className="replay-round-chart">
      <div className="replay-chart-stage" {...stageProps}>
        <div className="replay-chart-scroll" {...scrollProps}>
        <svg viewBox={`0 0 ${w} ${h}`} style={{ minWidth }}>
          {[0, 0.25, 0.5, 0.75, 1].map((t) => {
            const y = padT + innerH * (1 - t);
            return (
              <g key={t}>
                <line x1={padL} y1={y} x2={w - padR} y2={y} stroke="var(--border-color)" strokeDasharray="3 3" />
                <text x={padL - 6} y={y + 4} textAnchor="end" fontSize="10" fill="var(--text-muted)">
                  {Math.round(maxVal * t)}
                </text>
              </g>
            );
          })}

          {activeRow && (
            <line
              x1={activeX}
              y1={padT}
              x2={activeX}
              y2={padT + innerH}
              stroke="rgba(16, 185, 129, 0.65)"
              strokeWidth="1.5"
              strokeDasharray="4 3"
            />
          )}

          {rows.map((r, i) => (
            <text
              key={r.round}
              x={xFor(i)}
              y={h - 8}
              textAnchor="middle"
              fontSize="10"
              fontWeight={hoveredIdx === i ? 700 : 400}
              fill={hoveredIdx === i ? '#10b981' : 'var(--text-secondary)'}
            >
              R{r.round}
            </text>
          ))}

          {orderedPlayers.map((p) => {
            const color = playerSeatColor(p);
            const dimmed = focusedPid !== null && focusedPid !== p.id;
            const pts = rows.flatMap((r, i) => {
              const v = trendCounter(r, p, metric);
              return v == null ? [] : [{ x: xFor(i), y: yFor(v), idx: i, round: r.round }];
            });
            return (
              <g key={p.id} style={{ opacity: dimmed ? 0.18 : 1, transition: 'opacity 0.18s ease' }}>
                <path
                  className="replay-trend-line"
                  fill="none"
                  stroke={color}
                  strokeWidth={focusedPid === p.id ? '3.1' : '2.4'}
                  strokeLinecap="round"
                  strokeLinejoin="round"
                  d={trendPath(pts)}
                />
                {pts.map(pt => (
                  <circle
                    key={`${p.id}-${pt.round}`}
                    cx={pt.x}
                    cy={pt.y}
                    r={hoveredIdx === pt.idx ? '5.2' : focusedPid === p.id ? '4.1' : '3.3'}
                    fill={color}
                    stroke="#ffffff"
                    strokeWidth={hoveredIdx === pt.idx ? '1.5' : '0.8'}
                  />
                ))}
              </g>
            );
          })}

          {rows.map((r, i) => {
            const cx = xFor(i);
            const rx = Math.max(padL, cx - colHalf);
            const rw = Math.min(w - padR, cx + colHalf) - rx;
            return (
              <rect
                key={`hit-${r.round}`}
                x={rx}
                y={padT}
                width={Math.max(8, rw)}
                height={innerH + 18}
                fill="transparent"
                style={{ cursor: 'crosshair' }}
                {...hit(i)}
              />
            );
          })}
        </svg>
        </div>

        {activeRow && (
          <div className="replay-chart-tooltip" style={style}>
            <strong>截至第 {activeRow.round} 轮 · {TREND_METRICS.find((m) => m.key === metric)?.label}</strong>
            {(focusedPid ? report.players.filter((p) => p.id === focusedPid) : [...report.players])
              .sort((a, b) => (trendCounter(activeRow, b, metric) ?? -1) - (trendCounter(activeRow, a, metric) ?? -1))
              .map((p) => (
                <div key={p.id} className="replay-chart-tooltip-row">
                  <span>
                    <i style={{ background: playerSeatColor(p) }} />
                    {p.label} {heroDisplayName(p)}
                  </span>
                  <strong>{trendReading(trendCounter(activeRow, p, metric), gains.get(p.id)?.get(activeRow.round))}</strong>
                </div>
              ))}
          </div>
        )}
      </div>

      <ReplayPlayerLegend players={report.players} activePlayerId={focusedPid} onSelect={setFocusedPid} />
    </div>
  );
};

const RoundEconomySvg: React.FC<{ report: ReplayAnalysisReport; rows: ReplayAnalysisReport['roundEconomy'] }> = ({ report, rows }) => {
  const { hoveredIdx, style, stageProps, hit, scrollProps } = useRoundInspection();
  const [focusedPid, setFocusedPid] = useState<string | null>(null);

  if (rows.length === 0) {
    return <p style={{ fontSize: 13, color: 'var(--text-secondary)' }}>暂无逐轮经济统计。</p>;
  }

  let maxNet = 10;
  let minNet = 0;
  for (const r of rows) {
    for (const p of report.players) {
      const v = economyNet(r.players?.[p.id]?.net);
      if (v == null) continue;
      if (v > maxNet) maxNet = v;
      if (v < minNet) minNet = v;
    }
  }
  const span = Math.max(1, maxNet - minNet);

  const { width: w, minWidth, left: padL, right: padR, group: groupW, bar: barW, gap, barsWidth } =
    roundChartLayout(rows.length, rows[rows.length - 1].round, report.players.length);
  const h = 238;
  const padT = 18;
  const padB = 30;
  const innerH = h - padT - padB;
  const zeroY = padT + (maxNet / span) * innerH;
  const activeRow = hoveredIdx != null ? rows[hoveredIdx] : null;

  return (
    <div className="replay-round-chart">
      <div className="replay-chart-stage" {...stageProps}>
        <div className="replay-chart-scroll" {...scrollProps}>
        <svg viewBox={`0 0 ${w} ${h}`} style={{ minWidth }}>
          <line x1={padL} y1={zeroY} x2={w - padR} y2={zeroY} stroke="var(--text-muted)" strokeWidth="1" />
          <text x={padL - 6} y={padT + 8} textAnchor="end" fontSize="10" fill="var(--text-muted)">
            +{Math.round(maxNet)}
          </text>
          <text x={padL - 6} y={zeroY + 4} textAnchor="end" fontSize="10" fill="var(--text-muted)">
            0
          </text>
          {minNet < 0 && (
            <text x={padL - 6} y={padT + innerH} textAnchor="end" fontSize="10" fill="var(--text-muted)">
              {Math.round(minNet)}
            </text>
          )}

          {activeRow && (
            <rect
              x={padL + hoveredIdx! * groupW + 2}
              y={padT}
              width={Math.max(4, groupW - 4)}
              height={innerH}
              rx="6"
              fill="rgba(59, 130, 246, 0.08)"
              stroke="rgba(59, 130, 246, 0.35)"
              strokeDasharray="3 3"
            />
          )}

          {rows.map((r, ri) => {
            const cx = padL + ri * groupW + groupW / 2;
            const startX = cx - barsWidth / 2;
            return (
              <g key={r.round}>
                {report.players.map((p, pi) => {
                  const st = r.players?.[p.id];
                  const net = economyNet(st?.net);
                  if (net == null) return null;
                  const yVal = padT + ((maxNet - net) / span) * innerH;
                  const y = Math.min(zeroY, yVal);
                  const bh = Math.max(2, Math.abs(zeroY - yVal));
                  const dimmed = focusedPid !== null && focusedPid !== p.id;
                  return (
                    <rect
                      key={`${r.round}-${p.id}`}
                      className="replay-eco-bar"
                      x={startX + pi * (barW + gap)}
                      y={y}
                      width={barW}
                      height={bh}
                      rx="2"
                      fill={playerSeatColor(p)}
                      opacity={dimmed ? 0.18 : hoveredIdx === ri ? 1 : 0.88}
                      style={{ transition: 'opacity 0.16s ease' }}
                    />
                  );
                })}
                <text
                  x={cx}
                  y={h - 8}
                  textAnchor="middle"
                  fontSize="10"
                  fontWeight={hoveredIdx === ri ? 700 : 400}
                  fill={hoveredIdx === ri ? '#3b82f6' : 'var(--text-secondary)'}
                >
                  R{r.round}
                </text>
                <rect
                  x={padL + ri * groupW}
                  y={padT}
                  width={groupW}
                  height={innerH + 18}
                  fill="transparent"
                  style={{ cursor: 'crosshair' }}
                  {...hit(ri)}
                />
              </g>
            );
          })}
        </svg>
        </div>

        {activeRow && (
          <div className="replay-chart-tooltip" style={style}>
            <strong>{activeRow.label || `第 ${activeRow.round} 轮`} · 净经济</strong>
            {(focusedPid ? report.players.filter((p) => p.id === focusedPid) : report.players).map((p) => {
              const st = activeRow.players?.[p.id];
              const net = economyNet(st?.net);
              return (
                <div key={p.id} className="replay-chart-tooltip-row">
                  <span>
                    <i style={{ background: playerSeatColor(p) }} />
                    {p.label} {heroDisplayName(p)}
                  </span>
                  <strong className={net == null ? undefined : net > 0 ? 'eco-pos' : net < 0 ? 'eco-neg' : undefined}>
                    {formatSignedInt(net)}
                  </strong>
                </div>
              );
            })}
          </div>
        )}
      </div>

      <ReplayPlayerLegend players={report.players} activePlayerId={focusedPid} onSelect={setFocusedPid} />
    </div>
  );
};
