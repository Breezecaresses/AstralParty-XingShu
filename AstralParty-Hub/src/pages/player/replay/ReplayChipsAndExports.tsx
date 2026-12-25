import React, { useMemo, useState } from 'react';
import { ArrowUpRight, Download, FileCode2, FileJson, Image as ImageIcon, Printer } from 'lucide-react';
import type { ReplayAnalysisReport } from '../../../shared/webCloudClient';
import { replayMissions } from '../../../shared/replayEvidence';
import { bossFinisher, formatBossDamage, missionProgress } from './replayOverview';
import { replayEventTargets } from './replayNavigation';
import { chipPlayerName, chipPoolLabel, chosenChip, heldChipNames, replayChipIcon } from './replayChipIcons';
import {
  buildStandaloneHtmlReport, formatPre6Rate, individualRank, posterPages, pre6Rate, renderChipPoster,
  reportObservations, rerollSummary, rerollText,
} from './replayExports';
import {
  bossDamageValue,
  formatDuration,
  formatInt,
  formatSignedInt,
  heroDisplayName,
  isCooperativeReplay,
  playerSeatColor,
  reportBossTotal,
  replayOutcome,
  replayReportPerspective,
  replayRoundLabel,
} from './replayShared';

function safeFilenameToken(raw: string): string {
  const cleaned = String(raw || '').replace(/[\\/:*?"<>|\x00-\x1f]+/g, '_').replace(/^\.+|\.+$/g, '').trim();
  return (cleaned || 'replay').slice(0, 80);
}

function triggerDownload(filename: string, content: BlobPart, mime: string) {
  const blob = new Blob([content], { type: mime });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = filename;
  document.body.appendChild(a);
  a.click();
  document.body.removeChild(a);
  window.setTimeout(() => URL.revokeObjectURL(url), 30_000);
}

function ChipPosterExport({ report, compact = false }: { report: ReplayAnalysisReport; compact?: boolean }) {
  const pages = useMemo(() => posterPages(report), [report]);
  const [page, setPage] = useState(1);
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState(false);

  async function download() {
    if (busy) return;
    setBusy(true);
    setFailed(false);
    try {
      const image = await renderChipPoster(report, page);
      const suffix = pages.length > 1 ? `-${page}-of-${pages.length}` : '';
      triggerDownload(`xingshu-chips-${safeFilenameToken(report.replayId)}${suffix}.png`, image, 'image/png');
    } catch {
      setFailed(true);
    } finally {
      setBusy(false);
    }
  }

  return (
    <div style={{ display: 'grid', alignContent: 'start', gap: 8 }}>
      {pages.length > 1 && (
        <label>
          分页保存{' '}
          <select className="replay-select" value={page} disabled={busy} onChange={e => setPage(Number(e.target.value))}>
            {pages.map((part, i) => <option key={i} value={i + 1}>
              第 {i + 1} / {pages.length} 页 · {part.end > part.start ? `第 ${part.start + 1}–${part.end} 次` : '玩家战绩'}
            </option>)}
          </select>
        </label>
      )}
      <button type="button" className={compact ? 'btn btn-sm' : 'panel'}
        style={compact ? undefined : { textAlign: 'left', cursor: 'pointer', display: 'grid', gap: 8 }}
        disabled={busy} onClick={download}>
        {compact ? <>
          <ImageIcon size={14} />
          <span>{busy ? '正在生成…' : pages.length > 1 ? `导出第 ${page} 页筹码长图 (.png)` : '导出全局筹码长图 (.png)'}</span>
        </> : <>
          <strong style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <ImageIcon size={16} color="#8b5cf6" />
            <span>生成筹码总结海报 PNG</span>
          </strong>
          <span style={{ fontSize: 12.5, color: 'var(--text-secondary)' }}>
            1080px 宽长图，含 {report.players.length} 名角色战绩与 {report.chipEvents.length} 次筹码选择。
          </span>
          <span className="replay-link-btn">
            <Download size={13} /> {busy ? '正在生成…' : pages.length > 1 ? `保存第 ${page} 页 .png` : '导出 .png'}
          </span>
        </>}
      </button>
      {failed && <span role="alert">图片生成失败，请重试或导出 HTML 战报。</span>}
    </div>
  );
}

export const ReplayChipsTab: React.FC<{
  report: ReplayAnalysisReport;
  onJumpToStep: (stepIndex: number) => void;
}> = ({ report, onJumpToStep }) => {
  const [playerFilter, setPlayerFilter] = useState<string>('all');
  const targets = useMemo(() => replayEventTargets(report), [report]);

  const events = useMemo(() => {
    if (playerFilter === 'all') return report.chipEvents;
    return report.chipEvents.filter((e) => e.pid === playerFilter);
  }, [report.chipEvents, playerFilter]);

  return (
    <div style={{ display: 'grid', gap: 16 }}>
      <section className="panel" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 12, flexWrap: 'wrap' }}>
        <div>
          <h3 style={{ fontSize: 17, margin: 0 }}>筹码选择与刷新记录</h3>
          <p style={{ fontSize: 12.5, color: 'var(--text-secondary)', margin: '4px 0 0' }}>
            共 {events.length} 条记录 · {rerollSummary(events)}
          </p>
        </div>

        <div style={{ display: 'flex', gap: 10, alignItems: 'center', flexWrap: 'wrap' }}>
          <div className="replay-pill-tabs">
            <button
              type="button"
              className={`replay-pill-tab${playerFilter === 'all' ? ' active' : ''}`}
              onClick={() => setPlayerFilter('all')}
            >
              全部玩家
            </button>
            {report.players.map((p) => (
              <button
                key={p.id}
                type="button"
                className={`replay-pill-tab${playerFilter === p.id ? ' active' : ''}`}
                onClick={() => setPlayerFilter(p.id)}
              >
                {p.label} {heroDisplayName(p)}
              </button>
            ))}
          </div>

          <ChipPosterExport report={report} compact />
        </div>
      </section>

      {events.length === 0 ? (
        <section className="panel">
          <p style={{ color: 'var(--text-secondary)', fontSize: 13 }}>当前筛选条件下无筹码选择事件。</p>
        </section>
      ) : (
        <div style={{ display: 'grid', gap: 12 }}>
          {events.map((ev, idx) => {
            const pMeta = report.players.find((p) => p.id === ev.pid);
            const chosen = chosenChip(ev);
            const target = targets.get(ev);
            return (
              <section key={`${ev.round}-${ev.pid}-${ev.order}-${idx}`} className="panel" style={{ display: 'grid', gap: 12 }}>
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
                  <div style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
                    <span className="replay-badge info">第 {ev.round} 轮</span>
                    <strong style={{ color: playerSeatColor(pMeta, 1) }}>
                      {chipPlayerName(ev, pMeta)}
                    </strong>
                    <span style={{ fontSize: 12.5, color: 'var(--text-secondary)' }}>
                      来源：{ev.source || '筹码'}{ev.order != null && ` · 第 ${ev.order} 次`} · {rerollText(ev.rerollCount)}
                    </span>
                  </div>
                  <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                    <span className={`replay-badge ${chosen.tone}`}>
                      {chosen.id != null && '已选 '}{chosen.name}
                    </span>
                    {target && (
                      <button type="button" className="btn btn-sm" onClick={() => onJumpToStep(target.position)}>
                        <span>{target.precision === 'step' ? '定位回放步' : '查看本轮'}</span>
                        <ArrowUpRight size={13} />
                      </button>
                    )}
                  </div>
                </div>

                <div style={{ display: 'grid', gap: 10 }}>
                  {(ev.pools || []).map((pool, pi) => (
                    <div key={pi} style={{ display: 'grid', gap: 6 }}>
                      <div style={{ fontSize: 11.5, color: 'var(--text-muted)' }}>
                        {chipPoolLabel(ev, pi)}
                      </div>
                      <div className="replay-chip-pool">
                        {pool.map((raw, ci) => {
                          const chip = replayChipIcon(raw, ci);
                          const isChosen =
                            pi === ev.pools.length - 1 && raw.id === chosen.id;
                          return (
                            <div
                              key={chip.key}
                              className={`replay-chip-option${isChosen ? ' chosen' : ''}`}
                            >
                              <div style={{ display: 'flex', justifyContent: 'space-between', gap: 6, alignItems: 'center' }}>
                                <strong>{chip.name}</strong>
                                {isChosen && <span className="replay-badge ok">选中</span>}
                              </div>
                              {chip.text && (
                                <div style={{ fontSize: 11.5, color: 'var(--text-secondary)', marginTop: 4 }}>
                                  {chip.text}
                                </div>
                              )}
                            </div>
                          );
                        })}
                      </div>
                    </div>
                  ))}
                </div>
              </section>
            );
          })}
        </div>
      )}
    </div>
  );
};

type ReportSortKey =
  | 'slot'
  | 'totalDamage'
  | 'realDamage'
  | 'bossDamage'
  | 'killCount'
  | 'netEconomy'
  | 'starSpend'
  | 'pre6Willingness';

export const ReplayFullReportTab: React.FC<{ report: ReplayAnalysisReport }> = ({ report }) => {
  const [sortKey, setSortKey] = useState<ReportSortKey>('slot');
  const [sortDir, setSortDir] = useState<'asc' | 'desc'>('asc');

  const observations = useMemo(() => reportObservations(report), [report]);
  const missions = replayMissions(report);
  const finisher = bossFinisher(report);
  const bossTotal = reportBossTotal(report);
  const coop = isCooperativeReplay(report.meta.modeId, report.players.length);

  const sortedPlayers = useMemo(() => {
    const list = [...report.players];
    list.sort((a, b) => {
      const av = sortKey === 'pre6Willingness' ? pre6Rate(a, report.meta.rounds) :
        sortKey === 'bossDamage' ? bossDamageValue(a.bossDamage) : a[sortKey];
      const bv = sortKey === 'pre6Willingness' ? pre6Rate(b, report.meta.rounds) :
        sortKey === 'bossDamage' ? bossDamageValue(b.bossDamage) : b[sortKey];
      if (av == null || bv == null) return av == null && bv == null ? a.slot - b.slot : av == null ? 1 : -1;
      if (av === bv) return a.slot - b.slot;
      return sortDir === 'asc' ? av - bv : bv - av;
    });
    return list;
  }, [report.players, report.meta.rounds, sortKey, sortDir]);

  const toggleSort = (key: ReportSortKey) => {
    if (sortKey === key) {
      setSortDir((d) => (d === 'desc' ? 'asc' : 'desc'));
    } else {
      setSortKey(key);
      setSortDir(key === 'slot' ? 'asc' : 'desc');
    }
  };

  const sortArrow = (key: ReportSortKey) => {
    if (sortKey !== key) return '↕';
    return sortDir === 'desc' ? '▼' : '▲';
  };

  return (
    <section className="panel replay-print-report" style={{ display: 'grid', gap: 18 }}>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 12, flexWrap: 'wrap' }}>
        <div>
          <h3 style={{ fontSize: 19, margin: 0 }}>
            {[report.meta.mapName, report.meta.difficultyName].filter(Boolean).join(' · ')} 完整复盘报告
          </h3>
          <p style={{ fontSize: 12.5, color: 'var(--text-secondary)', margin: '4px 0 0' }}>
            {replayReportPerspective(report)} · 对局编号 {report.replayId} · {replayRoundLabel(report.meta.rounds)} · {formatDuration(report.meta.durationSec)} ·{' '}
            {replayOutcome(report).label} · {report.meta.roomMode} · {report.meta.version}
          </p>
        </div>
        <button type="button" className="btn btn-primary btn-sm no-print" onClick={() => window.print()}>
          <Printer size={14} />
          <span>打印 / 另存 PDF</span>
        </button>
      </div>

      <div className="replay-table-wrap">
        <table className="replay-table">
          <thead>
            <tr>
              <th>
                <button type="button" className="replay-sort-btn" onClick={() => toggleSort('slot')}>
                  席位 <span>{sortArrow('slot')}</span>
                </button>
              </th>
              <th>角色 / 玩家</th>
              <th className="num">
                <button type="button" className="replay-sort-btn" onClick={() => toggleSort('totalDamage')}>
                  输出伤害 / 有效 <span>{sortArrow('totalDamage')}</span>
                </button>
              </th>
              <th className="num">
                <button type="button" className="replay-sort-btn" onClick={() => toggleSort('bossDamage')}>
                  任务怪 / Boss{bossTotal ? '（占比）' : ''} <span>{sortArrow('bossDamage')}</span>
                </button>
              </th>
              <th className="num">
                <button type="button" className="replay-sort-btn" onClick={() => toggleSort('killCount')}>
                  击倒/倒下/治疗 <span>{sortArrow('killCount')}</span>
                </button>
              </th>
              <th className="num">
                <button type="button" className="replay-sort-btn" onClick={() => toggleSort('netEconomy')}>
                  净经济 / 升星 <span>{sortArrow('netEconomy')}</span>
                </button>
              </th>
              <th className="num">
                {coop && '转出 / '}
                <button type="button" className="replay-sort-btn" onClick={() => toggleSort('pre6Willingness')}>
                  前 6 轮代付率 <span>{sortArrow('pre6Willingness')}</span>
                </button>
              </th>
              <th>结算持有筹码</th>
            </tr>
          </thead>
          <tbody>
            {sortedPlayers.map((p) => {
              const rank = individualRank(report, p);
              return <tr key={p.id}>
                <td>
                  <strong style={{ color: playerSeatColor(p) }}>{p.label}</strong>
                </td>
                <td>
                  <div style={{ display: 'flex', alignItems: 'center', gap: 6, flexWrap: 'wrap' }}>
                    <strong>{heroDisplayName(p)}</strong>
                    <span style={{ fontSize: 11.5, color: 'var(--text-secondary)' }}>({p.nick})</span>
                    {rank != null && (
                      <span className="replay-badge info">第 {rank} 名</span>
                    )}
                    {p === finisher && <span className="replay-badge ok">Boss 最后一击</span>}
                  </div>
                </td>
                <td className="num">
                  <strong>{formatInt(p.totalDamage)}</strong> / {formatInt(p.realDamage)}
                </td>
                <td className="num">
                  {formatInt(p.taskMonsterDamage)} / {formatBossDamage(p.bossDamage, bossTotal)}
                </td>
                <td className="num">
                  {formatInt(p.killCount)} / {formatInt(p.totalDie)} / {formatInt(p.treatmentScore)}
                </td>
                <td className="num">
                  <strong className={p.netEconomy > 0 ? 'eco-pos' : p.netEconomy < 0 ? 'eco-neg' : undefined}>
                    {formatSignedInt(p.netEconomy)}
                  </strong>{' '}
                  / {formatInt(p.starSpend)}
                </td>
                <td className="num">{coop && formatInt(p.transferOut) + ' / '}{formatPre6Rate(p, report.meta.rounds)}</td>
                <td style={{ fontSize: 11.5, minWidth: 160 }}>{heldChipNames(p.relics) || '—'}</td>
              </tr>;
            })}
          </tbody>
        </table>
      </div>

      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(260px, 1fr))', gap: 14 }}>
        {observations.length > 0 && <div>
          <h4 style={{ fontSize: 14.5, margin: '0 0 8px' }}>{coop ? '协作记录' : '本局观察'}</h4>
          <ul style={{ margin: 0, paddingLeft: 18, fontSize: 13, lineHeight: 1.7 }}>
            {observations.map((h, i) => (
              <li key={i}>{h}</li>
            ))}
          </ul>
        </div>}
        {missions.length > 0 && <div>
          <h4 style={{ fontSize: 14.5, margin: '0 0 8px' }}>地图任务进度</h4>
          <ul style={{ margin: 0, paddingLeft: 18, fontSize: 13, lineHeight: 1.7 }}>
            {missions.map((m, i) => {
              const { completed, percent, status } = missionProgress(m, report.meta.rounds);
              return <li key={i}>
                {m.title}{(!completed || percent != null) && ` — ${formatInt(m.progress)}/${formatInt(m.total)}`} · {status}
              </li>;
            })}
          </ul>
        </div>}
      </div>
    </section>
  );
};

export const ReplayExportsTab: React.FC<{ report: ReplayAnalysisReport }> = ({ report }) => {
  return (
    <section className="panel" style={{ display: 'grid', gap: 14 }}>
      <div>
        <h3 style={{ fontSize: 17, margin: 0 }}>导出战报</h3>
        <p style={{ fontSize: 12.5, color: 'var(--text-secondary)', margin: '4px 0 0' }}>
          全部战报均在本机生成，包含对局编号和玩家昵称，分享前请确认。
        </p>
      </div>

      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 12 }}>
        <button
          type="button"
          className="panel"
          style={{ textAlign: 'left', cursor: 'pointer', display: 'grid', gap: 8 }}
          onClick={() =>
            triggerDownload(
              `xingshu-report-${safeFilenameToken(report.replayId)}.html`,
              buildStandaloneHtmlReport(report),
              'text/html;charset=utf-8',
            )
          }
        >
          <strong style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <FileCode2 size={16} color="#10b981" />
            <span>导出独立 HTML 战报</span>
          </strong>
          <span style={{ fontSize: 12.5, color: 'var(--text-secondary)' }}>
            含玩家战斗、经济表、本局观察与筹码记录，适合发群存档。
          </span>
          <span className="replay-link-btn">
            <Download size={13} /> 导出 .html
          </span>
        </button>

        <button
          type="button"
          className="panel"
          style={{ textAlign: 'left', cursor: 'pointer', display: 'grid', gap: 8 }}
          onClick={() =>
            triggerDownload(
              `xingshu-analysis-${safeFilenameToken(report.replayId)}.json`,
              JSON.stringify(report, null, 2),
              'application/json;charset=utf-8',
            )
          }
        >
          <strong style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <FileJson size={16} color="#3b82f6" />
            <span>导出完整结构化 JSON</span>
          </strong>
          <span style={{ fontSize: 12.5, color: 'var(--text-secondary)' }}>
            含玩家 UID、手牌、转账与任务数据，以及全部 {report.steps.length} 步棋盘帧。分享前请确认可以公开这些信息。
          </span>
          <span className="replay-link-btn">
            <Download size={13} /> 导出 .json
          </span>
        </button>

        <ChipPosterExport report={report} />
      </div>
    </section>
  );
};
