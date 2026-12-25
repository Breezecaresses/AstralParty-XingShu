import type { ReplayAnalysisReport, ReplayPlayerReport } from '../../../shared/webCloudClient.ts';
import { hasCompleteRoster } from '../../../shared/replayEvidence.ts';
import { reportObservations } from './replayReview.ts';
import { formatBossDamage } from './replayOverview.ts';
import { chipPlayerName, chosenChip, heldChipNames } from './replayChipIcons.ts';
import {
  formatDuration, formatInt, formatPercent, heroDisplayName, individualRank, isCooperativeReplay,
  bossDamageValue, playerSeatColor, replayMode, replayOutcome, replayReportPerspective, replayRoundLabel, reportBossTotal,
} from './replayShared.ts';

const PLAYER_HEIGHT = 84;
const CHIP_HEIGHT = 42;
const CHROME_HEIGHT = 260;
const MAX_HEIGHT = 4000;

export { individualRank, reportObservations };

// These counters count rounds for one player, not transfers across the team.
// Reject impossible counters before considering a legacy percentage.
function validPre6Counts({ pre6PayCount: paid, pre6OppCount: chances }: ReplayPlayerReport, rounds: number) {
  const limit = Math.min(6, rounds);
  return Number.isSafeInteger(rounds) && rounds > 0 &&
    (chances == null || (Number.isSafeInteger(chances) && chances >= 0 && chances <= limit)) &&
    (paid == null || (Number.isSafeInteger(paid) && paid >= 0 && paid <= (chances ?? limit)));
}

export function pre6Rate(p: ReplayPlayerReport, rounds = 6) {
  const { pre6PayCount: paid, pre6OppCount: chances, pre6Willingness: rate } = p;
  if (!validPre6Counts(p, rounds) || chances === 0) return undefined;
  if (paid != null && chances != null) return 100 * paid / chances;
  return rate != null && Number.isFinite(rate) && rate >= 0 && rate <= 100 ? rate : undefined;
}

export function formatPre6Rate(p: ReplayPlayerReport, rounds = 6) {
  if (!validPre6Counts(p, rounds)) return '—';
  if (p.pre6OppCount === 0 && (p.pre6PayCount ?? 0) === 0) return '无机会';
  const rate = pre6Rate(p, rounds);
  return rate == null ? '—' : formatPercent(rate);
}

export function formatPre6Counts(p: ReplayPlayerReport, rounds: number) {
  if (!validPre6Counts(p, rounds)) return '代付轮次无法核实';
  if (p.pre6PayCount == null || p.pre6OppCount == null) return '未记录完整轮次';
  return `${formatInt(p.pre6PayCount)} 轮代付 / ${formatInt(p.pre6OppCount)} 轮机会`;
}



export function rerollText(count: number | null | undefined) {
  return count != null && Number.isSafeInteger(count) && count >= 0 ? `刷新 ${count} 次` : '刷新次数未知';
}

export function rerollSummary(events: ReplayAnalysisReport['chipEvents']) {
  let total = 0;
  for (const { rerollCount } of events) {
    if (!Number.isSafeInteger(rerollCount) || rerollCount < 0) return '部分刷新次数未记录';
    total += rerollCount;
  }
  return rerollText(total);
}

interface PosterPage {
  playerStart: number;
  playerEnd: number;
  start: number;
  end: number;
  height: number;
}

// Keep each canvas bounded on phones and WebViews. Every entry belongs to
// exactly one page, with the player summary preceding the first chip.
export function posterPages(report: Pick<ReplayAnalysisReport, 'players' | 'chipEvents'>) {
  const pages: PosterPage[] = [];
  let playerStart = 0;
  let start = 0;
  do {
    const playerEnd = Math.min(report.players.length, playerStart + Math.floor((MAX_HEIGHT - CHROME_HEIGHT) / PLAYER_HEIGHT));
    const header = CHROME_HEIGHT + (playerEnd - playerStart) * PLAYER_HEIGHT;
    const end = playerEnd < report.players.length ? start
      : Math.min(report.chipEvents.length, start + Math.floor((MAX_HEIGHT - header) / CHIP_HEIGHT));
    pages.push({ playerStart, playerEnd, start, end, height: Math.max(520, header + (end - start) * CHIP_HEIGHT) });
    playerStart = playerEnd;
    start = end;
  } while (start < report.chipEvents.length || playerStart < report.players.length);
  return pages;
}

export async function renderChipPoster(report: ReplayAnalysisReport, pageNumber: number): Promise<Blob> {
  const pages = posterPages(report);
  const totalPages = pages.length;
  const page = pages[pageNumber - 1];
  if (!page) throw new Error('请选择可用的海报页码。');
  const width = 1080;
  const height = page.height;
  const canvas = document.createElement('canvas');
  canvas.width = width;
  canvas.height = height;
  const ctx = canvas.getContext('2d');
  if (!ctx) throw new Error('无法创建海报画布。');

  ctx.fillStyle = '#0f172a';
  ctx.fillRect(0, 0, width, height);

  ctx.fillStyle = '#10b981';
  ctx.font = 'bold 16px system-ui, sans-serif';
  ctx.fillText(`XINGSHU HUB · REPLAY #${report.replayId}`, 44, 48);

  ctx.fillStyle = '#f8fafc';
  ctx.font = 'bold 30px system-ui, sans-serif';
  ctx.fillText([report.meta.mapName, report.meta.difficultyName].filter(Boolean).join(' · '), 44, 88);

  ctx.fillStyle = '#94a3b8';
  ctx.font = '16px system-ui, sans-serif';
  ctx.fillText(
    `${replayReportPerspective(report)} · ${replayRoundLabel(report.meta.rounds)} · ${formatDuration(report.meta.durationSec)} · ${replayOutcome(report).label} · ${report.meta.version}`,
    44,
    120,
    width - 88,
  );

  if (totalPages > 1) {
    ctx.fillText(`第 ${pageNumber} / ${totalPages} 页`, 922, 48, 110);
  }
  const bossTotal = reportBossTotal(report);
  let y = 160;
  for (const [idx, p] of report.players.slice(page.playerStart, page.playerEnd).entries()) {
    ctx.fillStyle = 'rgba(30, 41, 59, 0.9)';
    ctx.fillRect(44, y, width - 88, 72);
    ctx.fillStyle = playerSeatColor(p, page.playerStart + idx + 1);
    ctx.fillRect(44, y, 6, 72);

    ctx.fillStyle = '#f8fafc';
    ctx.font = 'bold 18px system-ui, sans-serif';
    ctx.fillText(`${p.label} ${heroDisplayName(p)} · ${p.nick}`, 64, y + 28, width - 128);

    ctx.fillStyle = '#cbd5e1';
    ctx.font = '14px system-ui, sans-serif';
    const relicsText = heldChipNames(p.relics) || '无最终筹码记录';
    const rank = individualRank(report, p);
    const results = [`输出伤害 ${formatInt(p.totalDamage)}`, `净经济 ${formatInt(p.netEconomy)}`];
    if (rank != null) results.push(`第 ${rank} 名`);
    if (replayMode(report.meta.modeId) === 'pve') {
      if (p.treatmentScore > 0) results.push(`治疗量 ${formatInt(p.treatmentScore)}`);
      if (bossTotal || bossDamageValue(p.bossDamage)) results.push(`Boss 伤害 ${formatBossDamage(p.bossDamage, bossTotal)}`);
      if (p.transferOut > 0) results.push(`转出 ${formatInt(p.transferOut)} 星币`);
    }
    ctx.fillText(
      `${results.join(' · ')} · 筹码 ${relicsText}`,
      64,
      y + 54,
      width - 128,
    );
    y += PLAYER_HEIGHT;
  }

  y += 18;
  ctx.fillStyle = '#10b981';
  ctx.font = 'bold 18px system-ui, sans-serif';
  const range = totalPages > 1 && page.end > page.start ? ` · 第 ${page.start + 1}–${page.end} 次` : '';
  ctx.fillText(`筹码选择记录（共 ${report.chipEvents.length} 条）${range}`, 44, y);
  y += 28;

  for (const ev of report.chipEvents.slice(page.start, page.end)) {
    const chosen = chosenChip(ev);
    ctx.fillStyle = '#1e293b';
    ctx.fillRect(44, y, width - 88, 34);
    ctx.fillStyle = '#94a3b8';
    ctx.font = '13px system-ui, sans-serif';
    ctx.fillText(`R${ev.round} · ${chipPlayerName(ev, report.players.find(p => p.id === ev.pid))}`, 58, y + 22, 256);
    ctx.fillStyle = '#f8fafc';
    ctx.font = 'bold 14px system-ui, sans-serif';
    ctx.fillText(`选择：${chosen.name}`, 330, y + 22, 355);
    ctx.fillStyle = '#38bdf8';
    ctx.font = '13px system-ui, sans-serif';
    ctx.fillText(`${ev.source || '筹码'} · ${rerollText(ev.rerollCount)}`, 700, y + 22, 318);
    y += CHIP_HEIGHT;
  }

  return new Promise<Blob>((resolve, reject) => {
    canvas.toBlob(blob => {
      canvas.width = canvas.height = 0;
      if (blob?.size) resolve(blob);
      else reject(new Error('无法生成海报图片。'));
    }, 'image/png');
  });
}

function escapeHtml(text: unknown): string {
  return String(text ?? '')
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');
}

export function buildStandaloneHtmlReport(report: ReplayAnalysisReport): string {
  const observations = reportObservations(report);
  const coop = isCooperativeReplay(report.meta.modeId, report.players.length) && hasCompleteRoster(report);
  const bossTotal = reportBossTotal(report);
  const rowsHtml = report.players
    .map((p) => {
      const rank = individualRank(report, p);
      return `<tr>
      <td>${escapeHtml(p.label)}</td>
      <td>${escapeHtml(heroDisplayName(p))} (${escapeHtml(p.nick)})${rank ? ` · 第 ${rank} 名` : ''}</td>
      <td>${formatInt(p.totalDamage)}</td>
      <td>${formatInt(p.realDamage)}</td>
      <td>${formatInt(p.taskMonsterDamage)} / ${escapeHtml(formatBossDamage(p.bossDamage, bossTotal))}</td>
      <td>${formatInt(p.killCount)}/${formatInt(p.totalDie)}/${formatInt(p.treatmentScore)}</td>
      <td>${formatInt(p.netEconomy)}</td>
      <td>${coop ? formatInt(p.transferOut) + ' / ' : ''}${formatPre6Rate(p, report.meta.rounds)}</td>
    </tr>`;
    })
    .join('');

  const holdingsHtml = report.players.filter(p => p.relics.length).map(p =>
    `<li>${escapeHtml(p.label)} ${escapeHtml(heroDisplayName(p))} · ${escapeHtml(heldChipNames(p.relics))}</li>`
  ).join('');
  const chipsHtml = report.chipEvents
    .map((ev) => {
      const c = chosenChip(ev);
      const player = chipPlayerName(ev, report.players.find(p => p.id === ev.pid));
      return `<li>R${escapeHtml(ev.round)} · ${escapeHtml(player)} · <strong>${escapeHtml(c.name)}</strong> (${escapeHtml(ev.source || '筹码')}，${escapeHtml(rerollText(ev.rerollCount))})</li>`;
    })
    .join('');
  const reportHeading = [report.meta.mapName, report.meta.difficultyName].filter(Boolean).join(' · ');

  return `<!doctype html><html lang="zh-CN"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'"><title>星枢战报 #${escapeHtml(report.replayId)}</title>
  <style>body{font-family:system-ui,-apple-system,sans-serif;max-width:980px;margin:28px auto;padding:0 18px;color:#0f172a;line-height:1.6}
  h1,h2{margin:0 0 10px}table{width:100%;border-collapse:collapse;margin:14px 0}th,td{border:1px solid #cbd5e1;padding:8px 10px;text-align:left;font-size:13px}th{background:#f1f5f9}
  @media screen{body{overflow-wrap:anywhere}.players{overflow-x:auto}table{min-width:740px}th:first-child,td:first-child{width:3em}ul{padding-left:1.4em}}</style></head>
  <body><h1>${escapeHtml(reportHeading)}</h1>
  <p>${escapeHtml(replayReportPerspective(report))} · 对局编号 ${escapeHtml(report.replayId)} · ${escapeHtml(replayRoundLabel(report.meta.rounds))} · ${escapeHtml(formatDuration(report.meta.durationSec))} · ${escapeHtml(replayOutcome(report).label)} · 版本 ${escapeHtml(report.meta.version)}</p>
  <h2>玩家汇总</h2>
  <div class="players" role="region" aria-label="玩家汇总" tabindex="0"><table><thead><tr><th>席位</th><th>角色 / 玩家</th><th>输出伤害</th><th>有效</th><th>任务怪 / Boss 伤害</th><th>击倒/倒下/治疗</th><th>净经济</th><th>${coop ? '转出 / ' : ''}前 6 轮代付率</th></tr></thead><tbody>${rowsHtml}</tbody></table></div>
  ${observations.length ? `<h2>本局观察</h2><ul>${observations.map(h => `<li>${escapeHtml(h)}</li>`).join('')}</ul>` : ''}
  ${holdingsHtml ? `<h2>结算持有筹码</h2><ul>${holdingsHtml}</ul>` : ''}
  <h2>筹码选择 (${report.chipEvents.length} 次)</h2><ul>${chipsHtml || '<li>无筹码记录</li>'}</ul>
  </body></html>`;
}
