/**
 * High-DPI (2x Retina) editorial PNG poster renderer for the full-character
 * XingShu match statistics leaderboard. Admin-only export helper.
 */

export interface ExportHeroRow {
  heroId: number;
  name: string;
  slang: string;
  matches: number;
  picks: number;
  pickRate: number;
  winRate: number | null;
  giveUpRate: number | null;
  avgTurns: number | null;
  avgDeaths: number | null;
  avgDamage: number | null;
  avgTransfer: number | null;
  avgAttack: number | null;
  careerFights: number;
  avatarUrl: string;
  barColor: string;
}

export interface ExportHeroPosterOptions {
  title: string;
  difficultyLabel?: string;
  slotLabel: string;
  modeLabel: string;
  daysLabel: string;
  sortLabel: string;
  sortDirLabel: string;
  dateSpan: string;
  theme: 'light' | 'twilight';
  overview: {
    uniqueMatches: number;
    totalPicks: number;
    overallWinRate: number;
    overallGiveUpRate: number;
    avgTurns: number | null;
    avgDeaths: number | null;
    avgDamage: number | null;
    avgAttack: number | null;
    totalCareerFights: number;
  };
  heroes: ExportHeroRow[];
}

interface Palette {
  bg: string;
  cardBg: string;
  headBg: string;
  rowAltBg: string;
  border: string;
  borderStrong: string;
  ink: string;
  inkSub: string;
  inkMuted: string;
  accent: string;
  accentSoft: string;
  good: string;
  goodBg: string;
  warn: string;
  warnBg: string;
  bad: string;
  badBg: string;
  barTrack: string;
  top1Bg: string;
  top1Ink: string;
  top2Bg: string;
  top2Ink: string;
  top3Bg: string;
  top3Ink: string;
}

const LIGHT_PALETTE: Palette = {
  bg: '#f8fafc',
  cardBg: '#ffffff',
  headBg: '#f1f5f9',
  rowAltBg: '#fbfcfe',
  border: '#e2e8f0',
  borderStrong: '#cbd5e1',
  ink: '#0f172a',
  inkSub: '#334155',
  inkMuted: '#64748b',
  accent: '#e11d48',
  accentSoft: 'rgba(225, 29, 72, 0.1)',
  good: '#059669',
  goodBg: 'rgba(16, 185, 129, 0.14)',
  warn: '#b45309',
  warnBg: 'rgba(245, 158, 11, 0.16)',
  bad: '#be123c',
  badBg: 'rgba(225, 29, 72, 0.12)',
  barTrack: 'rgba(15, 23, 42, 0.08)',
  top1Bg: 'rgba(245, 158, 11, 0.2)',
  top1Ink: '#b45309',
  top2Bg: 'rgba(148, 163, 184, 0.24)',
  top2Ink: '#334155',
  top3Bg: 'rgba(217, 119, 6, 0.15)',
  top3Ink: '#9a3412',
};

const TWILIGHT_PALETTE: Palette = {
  bg: '#0e1220',
  cardBg: '#151a2b',
  headBg: '#1c2338',
  rowAltBg: '#181e31',
  border: 'rgba(226, 232, 240, 0.09)',
  borderStrong: 'rgba(226, 232, 240, 0.16)',
  ink: '#f1f5f9',
  inkSub: '#cbd5e1',
  inkMuted: '#94a3b8',
  accent: '#fb7185',
  accentSoft: 'rgba(251, 113, 133, 0.16)',
  good: '#34d399',
  goodBg: 'rgba(16, 185, 129, 0.18)',
  warn: '#fbbf24',
  warnBg: 'rgba(245, 158, 11, 0.18)',
  bad: '#fda4af',
  badBg: 'rgba(244, 63, 94, 0.18)',
  barTrack: 'rgba(226, 232, 240, 0.1)',
  top1Bg: 'rgba(251, 191, 36, 0.22)',
  top1Ink: '#fbbf24',
  top2Bg: 'rgba(148, 163, 184, 0.22)',
  top2Ink: '#e2e8f0',
  top3Bg: 'rgba(251, 146, 60, 0.2)',
  top3Ink: '#fdba74',
};

const FONT_SANS =
  '"PingFang SC", "Microsoft YaHei", "Noto Sans SC", -apple-system, BlinkMacSystemFont, "Segoe UI", sans-serif';
const FONT_NUM =
  '"JetBrains Mono", "DIN Alternate", "PingFang SC", "Microsoft YaHei", ui-monospace, monospace';

function fmtInt(n: number | null | undefined): string {
  if (n === null || n === undefined || Number.isNaN(n)) return '—';
  return Math.round(n).toLocaleString('zh-CN');
}

function fmtNum(n: number | null | undefined, digits = 1): string {
  if (n === null || n === undefined || Number.isNaN(n)) return '—';
  return n.toFixed(digits);
}

function fmtPct(n: number | null | undefined, digits = 1): string {
  if (n === null || n === undefined || Number.isNaN(n)) return '—';
  return `${n.toFixed(digits)}%`;
}

function fillRoundedRect(
  ctx: CanvasRenderingContext2D,
  x: number,
  y: number,
  w: number,
  h: number,
  r: number,
) {
  const rad = Math.min(r, w / 2, h / 2);
  ctx.beginPath();
  ctx.moveTo(x + rad, y);
  ctx.arcTo(x + w, y, x + w, y + h, rad);
  ctx.arcTo(x + w, y + h, x, y + h, rad);
  ctx.arcTo(x, y + h, x, y, rad);
  ctx.arcTo(x, y, x + w, y, rad);
  ctx.closePath();
}

function loadImageSafe(url: string): Promise<HTMLImageElement | null> {
  return new Promise((resolve) => {
    const img = new Image();
    img.crossOrigin = 'anonymous';
    const timer = window.setTimeout(() => resolve(null), 5000);
    img.onload = () => {
      window.clearTimeout(timer);
      resolve(img);
    };
    img.onerror = () => {
      window.clearTimeout(timer);
      resolve(null);
    };
    img.src = url;
  });
}

function sanitizeFileSegment(raw: string): string {
  return raw.replace(/[\\/:*?"<>|\s·()（）]+/g, '_').replace(/^_+|_+$/g, '');
}

export async function exportHeroRankingPosterPng(opts: ExportHeroPosterOptions): Promise<string> {
  const p = opts.theme === 'twilight' ? TWILIGHT_PALETTE : LIGHT_PALETTE;
  const rows = opts.heroes;

  // Preload all hero avatars in parallel (graceful fallback if any fails)
  const avatarEntries = await Promise.all(
    rows.map(async (h) => [h.heroId, await loadImageSafe(h.avatarUrl)] as const),
  );
  const avatarMap = new Map<number, HTMLImageElement | null>(avatarEntries);

  const dpr = 2;
  const width = 1480;
  const outerPad = 32;
  const cardX = outerPad;
  const cardW = width - outerPad * 2;
  const headerH = 128;
  const theadH = 42;
  const rowH = 46;
  const footerH = 62;
  const cardH = headerH + theadH + rows.length * rowH + footerH;
  const height = cardH + outerPad * 2;

  const canvas = document.createElement('canvas');
  canvas.width = width * dpr;
  canvas.height = height * dpr;
  const ctx = canvas.getContext('2d');
  if (!ctx) {
    throw new Error('浏览器不支持 Canvas 2D 渲染');
  }

  ctx.scale(dpr, dpr);
  ctx.textBaseline = 'middle';

  // Outer canvas backdrop
  ctx.fillStyle = p.bg;
  ctx.fillRect(0, 0, width, height);

  // Subtle decorative top wash
  const wash = ctx.createLinearGradient(0, 0, width, 240);
  if (opts.theme === 'twilight') {
    wash.addColorStop(0, 'rgba(251, 113, 133, 0.1)');
    wash.addColorStop(0.5, 'rgba(59, 130, 246, 0.08)');
    wash.addColorStop(1, 'rgba(16, 185, 129, 0.06)');
  } else {
    wash.addColorStop(0, 'rgba(225, 29, 72, 0.06)');
    wash.addColorStop(0.5, 'rgba(37, 99, 235, 0.05)');
    wash.addColorStop(1, 'rgba(16, 185, 129, 0.05)');
  }
  ctx.fillStyle = wash;
  ctx.fillRect(0, 0, width, 240);

  // Main rounded card container
  ctx.save();
  ctx.shadowColor = opts.theme === 'twilight' ? 'rgba(0,0,0,0.45)' : 'rgba(15,23,42,0.08)';
  ctx.shadowBlur = 24;
  ctx.shadowOffsetY = 8;
  fillRoundedRect(ctx, cardX, outerPad, cardW, cardH, 20);
  ctx.fillStyle = p.cardBg;
  ctx.fill();
  ctx.restore();

  // Clip inner card
  ctx.save();
  fillRoundedRect(ctx, cardX, outerPad, cardW, cardH, 20);
  ctx.clip();

  // Top rose-cobalt hairline strip
  const accentGrad = ctx.createLinearGradient(cardX, 0, cardX + cardW, 0);
  accentGrad.addColorStop(0, '#e11d48');
  accentGrad.addColorStop(0.55, '#2563eb');
  accentGrad.addColorStop(1, '#059669');
  ctx.fillStyle = accentGrad;
  ctx.fillRect(cardX, outerPad, cardW, 4);

  // ── Header Area ──────────────────────────────────────────────────────────
  const padX = cardX + 28;
  const headerTop = outerPad + 4;

  // Eyebrow dot + label
  ctx.fillStyle = p.good;
  ctx.beginPath();
  ctx.arc(padX + 4, headerTop + 26, 4, 0, Math.PI * 2);
  ctx.fill();

  ctx.font = `700 12px ${FONT_SANS}`;
  ctx.fillStyle = p.accent;
  ctx.textAlign = 'left';
  ctx.fillText('XINGSHU BOT TELEMETRY · 星枢全库数据统计（全部角色完整榜）', padX + 16, headerTop + 26);

  // Main Title
  ctx.font = `800 26px ${FONT_SANS}`;
  ctx.fillStyle = p.ink;
  ctx.fillText(`《吉星派对》${opts.title}`, padX, headerTop + 60);

  // Subtitle metadata line
  const subParts = [
    ...(opts.difficultyLabel ? [`难度：${opts.difficultyLabel}`] : []),
    `号位：${opts.slotLabel}`,
    `模式：${opts.modeLabel}`,
    `范围：${opts.daysLabel}`,
    `排序：按${opts.sortLabel}${opts.sortDirLabel}`,
    `角色数：${rows.length} 名`,
  ];
  if (opts.dateSpan) subParts.push(`覆盖：${opts.dateSpan}`);
  ctx.font = `500 13px ${FONT_SANS}`;
  ctx.fillStyle = p.inkMuted;
  ctx.fillText(subParts.join('  ·  '), padX, headerTop + 94);

  // Right-side 4 KPI Mini Pills inside header
  const kpis = [
    { label: '去重对局', value: fmtInt(opts.overview.uniqueMatches), tone: p.ink },
    { label: '筛选人次', value: fmtInt(opts.overview.totalPicks), tone: p.ink },
    { label: '综合胜率', value: fmtPct(opts.overview.overallWinRate, 1), tone: p.good },
    { label: '生涯总场', value: fmtInt(opts.overview.totalCareerFights), tone: p.ink },
  ];
  const kpiW = 122;
  const kpiH = 62;
  const kpiGap = 10;
  const kpiTotalW = kpis.length * kpiW + (kpis.length - 1) * kpiGap;
  let kx = cardX + cardW - 28 - kpiTotalW;
  const ky = headerTop + 30;

  for (const k of kpis) {
    fillRoundedRect(ctx, kx, ky, kpiW, kpiH, 12);
    ctx.fillStyle = p.headBg;
    ctx.fill();
    ctx.strokeStyle = p.border;
    ctx.lineWidth = 1;
    ctx.stroke();

    ctx.textAlign = 'left';
    ctx.font = `600 11px ${FONT_SANS}`;
    ctx.fillStyle = p.inkMuted;
    ctx.fillText(k.label, kx + 12, ky + 20);

    ctx.font = `800 17px ${FONT_NUM}`;
    ctx.fillStyle = k.tone;
    ctx.fillText(k.value, kx + 12, ky + 43);

    kx += kpiW + kpiGap;
  }

  // ── Column Geometry (total usable width = 1416 - 56 = 1360px) ───────────
  // Columns: #, 角色, 出场率, 场数, 人次, 胜率, 平均轮次, 平均倒地, 平均伤害, 平均转账, 平均攻击, 拔线率, 生涯总场
  const col = {
    rankCenter: cardX + 38,
    heroLeft: cardX + 68,
    ratePctRight: cardX + 340,
    rateBarLeft: cardX + 352,
    rateBarW: 112,
    matchesRight: cardX + 544,
    picksRight: cardX + 628,
    winRateRight: cardX + 716,
    turnsCenter: cardX + 802,
    deathsCenter: cardX + 892,
    damageRight: cardX + 998,
    transferRight: cardX + 1084,
    attackRight: cardX + 1170,
    giveUpRight: cardX + 1262,
    careerRight: cardX + cardW - 28,
  };

  // ── Table Header Row ─────────────────────────────────────────────────────
  const theadY = outerPad + headerH;
  ctx.fillStyle = p.headBg;
  ctx.fillRect(cardX, theadY, cardW, theadH);

  ctx.strokeStyle = p.border;
  ctx.lineWidth = 1;
  ctx.beginPath();
  ctx.moveTo(cardX, theadY);
  ctx.lineTo(cardX + cardW, theadY);
  ctx.moveTo(cardX, theadY + theadH);
  ctx.lineTo(cardX + cardW, theadY + theadH);
  ctx.stroke();

  const thMidY = theadY + theadH / 2;
  ctx.font = `700 12px ${FONT_SANS}`;
  ctx.fillStyle = p.inkMuted;

  ctx.textAlign = 'center';
  ctx.fillText('#', col.rankCenter, thMidY);
  ctx.textAlign = 'left';
  ctx.fillText('角色', col.heroLeft, thMidY);
  ctx.textAlign = 'right';
  ctx.fillText('出场率', col.rateBarLeft + col.rateBarW, thMidY);
  ctx.fillText('场数', col.matchesRight, thMidY);
  ctx.fillText('人次', col.picksRight, thMidY);
  ctx.fillText('胜率', col.winRateRight, thMidY);
  ctx.textAlign = 'center';
  ctx.fillText('平均轮次', col.turnsCenter, thMidY);
  ctx.fillText('平均倒地', col.deathsCenter, thMidY);
  ctx.textAlign = 'right';
  ctx.fillText('平均伤害', col.damageRight, thMidY);
  ctx.fillText('平均转账', col.transferRight, thMidY);
  ctx.fillText('平均攻击', col.attackRight, thMidY);
  ctx.fillText('拔线率', col.giveUpRight, thMidY);
  ctx.fillText('生涯总场', col.careerRight, thMidY);

  // ── Hero Rows ────────────────────────────────────────────────────────────
  const maxPickRate = Math.max(1, ...rows.map((r) => r.pickRate));
  const ov = opts.overview;

  const drawPill = (
    cx: number,
    cy: number,
    text: string,
    fg: string,
    bg: string | null,
    bold = true,
  ) => {
    if (bg) {
      const pw = 56;
      const ph = 24;
      fillRoundedRect(ctx, cx - pw / 2, cy - ph / 2, pw, ph, 6);
      ctx.fillStyle = bg;
      ctx.fill();
    }
    ctx.textAlign = 'center';
    ctx.font = `${bold ? 700 : 500} 13px ${FONT_NUM}`;
    ctx.fillStyle = fg;
    ctx.fillText(text, cx, cy);
  };

  rows.forEach((h, idx) => {
    const ry = theadY + theadH + idx * rowH;
    const midY = ry + rowH / 2;
    const rank = idx + 1;

    if (idx % 2 === 1) {
      ctx.fillStyle = p.rowAltBg;
      ctx.fillRect(cardX, ry, cardW, rowH);
    }

    // Bottom hairline
    ctx.strokeStyle = p.border;
    ctx.lineWidth = 1;
    ctx.beginPath();
    ctx.moveTo(cardX, ry + rowH);
    ctx.lineTo(cardX + cardW, ry + rowH);
    ctx.stroke();

    // 1. Rank badge
    if (rank <= 3) {
      const badgeBg = rank === 1 ? p.top1Bg : rank === 2 ? p.top2Bg : p.top3Bg;
      const badgeInk = rank === 1 ? p.top1Ink : rank === 2 ? p.top2Ink : p.top3Ink;
      fillRoundedRect(ctx, col.rankCenter - 13, midY - 11, 26, 22, 6);
      ctx.fillStyle = badgeBg;
      ctx.fill();
      ctx.fillStyle = badgeInk;
      ctx.font = `800 12px ${FONT_NUM}`;
    } else {
      ctx.fillStyle = p.inkMuted;
      ctx.font = `600 12.5px ${FONT_NUM}`;
    }
    ctx.textAlign = 'center';
    ctx.fillText(String(rank), col.rankCenter, midY);

    // 2. Avatar + Name + Slang
    const avSize = 30;
    const avX = col.heroLeft;
    const avY = midY - avSize / 2;
    const img = avatarMap.get(h.heroId);
    ctx.save();
    fillRoundedRect(ctx, avX, avY, avSize, avSize, 8);
    ctx.fillStyle = p.headBg;
    ctx.fill();
    ctx.clip();
    if (img && img.naturalWidth > 0) {
      ctx.drawImage(img, avX, avY, avSize, avSize);
    } else {
      ctx.fillStyle = h.barColor;
      ctx.fillRect(avX, avY, avSize, avSize);
      ctx.fillStyle = '#ffffff';
      ctx.font = `700 13px ${FONT_SANS}`;
      ctx.textAlign = 'center';
      ctx.fillText(h.name.slice(0, 1), avX + avSize / 2, midY);
    }
    ctx.restore();

    ctx.save();
    fillRoundedRect(ctx, avX, avY, avSize, avSize, 8);
    ctx.strokeStyle = p.borderStrong;
    ctx.lineWidth = 1;
    ctx.stroke();
    ctx.restore();

    const textX = avX + avSize + 10;
    ctx.textAlign = 'left';
    ctx.font = `700 13.5px ${FONT_SANS}`;
    ctx.fillStyle = p.ink;
    ctx.fillText(h.name, textX, midY);

    if (h.slang && h.slang !== h.name) {
      const nameW = ctx.measureText(h.name).width;
      ctx.font = `500 12px ${FONT_SANS}`;
      ctx.fillStyle = p.inkMuted;
      ctx.fillText(h.slang, textX + nameW + 7, midY + 0.5);
    }

    // 3. Pick rate % + horizontal colored bar
    ctx.textAlign = 'right';
    ctx.font = `600 12.5px ${FONT_NUM}`;
    ctx.fillStyle = p.inkSub;
    ctx.fillText(fmtPct(h.pickRate, 1), col.ratePctRight, midY);

    const barH = 7;
    const barY = midY - barH / 2;
    fillRoundedRect(ctx, col.rateBarLeft, barY, col.rateBarW, barH, 4);
    ctx.fillStyle = p.barTrack;
    ctx.fill();

    if (h.pickRate > 0) {
      const fillW = Math.max(4, Math.min(col.rateBarW, (h.pickRate / maxPickRate) * col.rateBarW));
      fillRoundedRect(ctx, col.rateBarLeft, barY, fillW, barH, 4);
      ctx.fillStyle = h.barColor;
      ctx.fill();
    }

    // 4. Matches & Picks
    ctx.font = `500 13px ${FONT_NUM}`;
    ctx.fillStyle = p.ink;
    ctx.fillText(fmtInt(h.matches), col.matchesRight, midY);
    ctx.fillText(fmtInt(h.picks), col.picksRight, midY);

    // 5. Win Rate (semantic tone)
    let wrColor = p.ink;
    if (h.winRate !== null) {
      const diff = h.winRate - ov.overallWinRate;
      if (diff >= 1.2) wrColor = p.good;
      else if (diff <= -1.8) wrColor = p.bad;
      else if (diff <= -0.8) wrColor = p.warn;
    } else {
      wrColor = p.inkMuted;
    }
    ctx.font = `700 13px ${FONT_NUM}`;
    ctx.fillStyle = wrColor;
    ctx.fillText(fmtPct(h.winRate, 1), col.winRateRight, midY);

    // 6. Avg Turns (pill highlight)
    if (h.avgTurns !== null) {
      const diff = ov.avgTurns !== null ? h.avgTurns - ov.avgTurns : 0;
      if (diff <= -0.35) {
        drawPill(col.turnsCenter, midY, fmtNum(h.avgTurns, 2), p.good, p.goodBg);
      } else if (diff >= 0.35) {
        drawPill(col.turnsCenter, midY, fmtNum(h.avgTurns, 2), p.warn, p.warnBg);
      } else {
        drawPill(col.turnsCenter, midY, fmtNum(h.avgTurns, 2), p.ink, null, false);
      }
    } else {
      drawPill(col.turnsCenter, midY, '—', p.inkMuted, null, false);
    }

    // 7. Avg Deaths (pill highlight)
    if (h.avgDeaths !== null) {
      const diff = ov.avgDeaths !== null ? h.avgDeaths - ov.avgDeaths : 0;
      if (diff <= -0.1) {
        drawPill(col.deathsCenter, midY, fmtNum(h.avgDeaths, 2), p.good, p.goodBg);
      } else if (diff >= 0.12) {
        drawPill(col.deathsCenter, midY, fmtNum(h.avgDeaths, 2), p.warn, p.warnBg);
      } else {
        drawPill(col.deathsCenter, midY, fmtNum(h.avgDeaths, 2), p.ink, null, false);
      }
    } else {
      drawPill(col.deathsCenter, midY, '—', p.inkMuted, null, false);
    }

    // 8. Avg Damage
    ctx.textAlign = 'right';
    if (h.avgDamage !== null) {
      ctx.font = `700 13px ${FONT_NUM}`;
      ctx.fillStyle = p.ink;
      ctx.fillText(fmtNum(h.avgDamage, 1), col.damageRight, midY);
    } else {
      ctx.font = `500 13px ${FONT_NUM}`;
      ctx.fillStyle = p.inkMuted;
      ctx.fillText('—', col.damageRight, midY);
    }

    // 9. Avg Transfer
    ctx.font = `500 13px ${FONT_NUM}`;
    ctx.fillStyle = h.avgTransfer !== null ? p.ink : p.inkMuted;
    ctx.fillText(fmtNum(h.avgTransfer, 1), col.transferRight, midY);

    // 10. Avg Attack
    ctx.fillStyle = h.avgAttack !== null ? p.ink : p.inkMuted;
    ctx.fillText(fmtNum(h.avgAttack, 2), col.attackRight, midY);

    // 11. GiveUp Rate
    if (h.giveUpRate !== null) {
      let gColor = p.inkSub;
      if (h.giveUpRate >= ov.overallGiveUpRate + 1.5 && h.giveUpRate >= 2.5) gColor = p.bad;
      else if (h.giveUpRate <= Math.max(0.5, ov.overallGiveUpRate - 0.8)) gColor = p.good;
      ctx.font = `700 12.5px ${FONT_NUM}`;
      ctx.fillStyle = gColor;
      ctx.fillText(fmtPct(h.giveUpRate, 2), col.giveUpRight, midY);
    } else {
      ctx.font = `500 12.5px ${FONT_NUM}`;
      ctx.fillStyle = p.inkMuted;
      ctx.fillText('—', col.giveUpRight, midY);
    }

    // 12. Career Total Fights
    ctx.font = `500 12.5px ${FONT_NUM}`;
    ctx.fillStyle = p.inkMuted;
    ctx.fillText(fmtInt(h.careerFights), col.careerRight, midY);
  });

  // ── Footer Band ──────────────────────────────────────────────────────────
  const footY = theadY + theadH + rows.length * rowH;
  ctx.fillStyle = p.headBg;
  ctx.fillRect(cardX, footY, cardW, footerH);

  const now = new Date();
  const stamp = `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}-${String(
    now.getDate(),
  ).padStart(2, '0')} ${String(now.getHours()).padStart(2, '0')}:${String(now.getMinutes()).padStart(2, '0')}`;

  ctx.textAlign = 'left';
  ctx.font = `500 12px ${FONT_SANS}`;
  ctx.fillStyle = p.inkMuted;
  ctx.fillText(
    `基准均值：胜率 ${fmtPct(ov.overallWinRate, 1)} · 轮次 ${fmtNum(ov.avgTurns, 2)} · 倒地 ${fmtNum(ov.avgDeaths, 2)} · 伤害 ${fmtNum(ov.avgDamage, 1)} · 攻击 ${fmtNum(ov.avgAttack, 2)}（已按 replayId 去重并剔除 AI）`,
    padX,
    footY + 23,
  );
  ctx.fillText(
    '数据来源：星枢 QQ Bot 全库对局与实时观战快照 · 仅公开聚合指标',
    padX,
    footY + 43,
  );

  ctx.textAlign = 'right';
  ctx.font = `700 12.5px ${FONT_SANS}`;
  ctx.fillStyle = p.inkSub;
  ctx.fillText('星枢工坊 · astralparty-xingshu.lanxichaxu.cn/xingshu-hub/stats', cardX + cardW - 28, footY + 23);
  ctx.font = `500 11.5px ${FONT_NUM}`;
  ctx.fillStyle = p.inkMuted;
  ctx.fillText(`导出时间：${stamp}`, cardX + cardW - 28, footY + 43);

  ctx.restore(); // end clip

  // Outer crisp border
  fillRoundedRect(ctx, cardX, outerPad, cardW, cardH, 20);
  ctx.strokeStyle = p.borderStrong;
  ctx.lineWidth = 1;
  ctx.stroke();

  // Encode to PNG Blob & trigger download
  const blob = await new Promise<Blob>((resolve, reject) => {
    canvas.toBlob((b) => {
      if (b) resolve(b);
      else reject(new Error('生成 PNG 图片失败'));
    }, 'image/png');
  });

  const dateSlug = `${now.getFullYear()}${String(now.getMonth() + 1).padStart(2, '0')}${String(
    now.getDate(),
  ).padStart(2, '0')}`;
  const diffSegment = opts.difficultyLabel ? `_${sanitizeFileSegment(opts.difficultyLabel)}` : '';
  const periodSegment = opts.daysLabel ? `_${sanitizeFileSegment(opts.daysLabel)}` : '';
  const fileName = `星枢角色排行${diffSegment}${periodSegment}_${sanitizeFileSegment(opts.slotLabel)}_${sanitizeFileSegment(
    opts.modeLabel,
  )}_按${sanitizeFileSegment(opts.sortLabel)}_${dateSlug}.png`;

  const objectUrl = URL.createObjectURL(blob);
  try {
    const link = document.createElement('a');
    link.href = objectUrl;
    link.download = fileName;
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
  } finally {
    window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1500);
  }

  return fileName;
}
