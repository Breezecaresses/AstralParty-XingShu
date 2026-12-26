import { characterName, gameCatalog, isPreviewCharacter, pickStaticEmoteAsset } from '../../../shared/gameLibrary.ts';
import { matchMode, uniquePlacement } from '../../../shared/matchResults.ts';
import { hasCompleteRoster } from '../../../shared/replayEvidence.ts';
import type { ReplayAnalysisReport, ReplayChipEvent, ReplayChipInfo, ReplayPlayerReport } from '../../../shared/webCloudClient.ts';

export const PLAYER_COLORS = ['#ec4899', '#3b82f6', '#8b5cf6', '#10b981'];

export const SAMPLE_REPLAY_ID = '1794507512315356';
export const DEFAULT_SERVER = 'cn';

type ReplayResult = Pick<ReplayAnalysisReport, 'meta' | 'players'> &
  Partial<Pick<ReplayAnalysisReport, 'steps' | 'roundTrends' | 'roundEconomy'>>;

export function replayMode(modeId: number, playerCount?: number) {
  const mode = matchMode(modeId, gameCatalog.modes);
  if (mode === 'pve') return 'pve';
  return (mode === 'individual' || mode === 'team') && (playerCount == null || playerCount >= 2)
    ? 'pvp' : 'unknown';
}

export function isIndividualContest(modeId: number, playerCount: number) {
  return playerCount >= 2 && matchMode(modeId, gameCatalog.modes) === 'individual';
}

// Solo, trial and practice reports can contain extra seats. Only the known
// co-op rules with at least two participants justify claims about teammates.
export function isCooperativeReplay(modeId: number, playerCount: number) {
  return playerCount >= 2 && replayMode(modeId) === 'pve' && [4, 9, 12].includes(modeId);
}

export function bossDamageValue(damage?: number) {
  return damage != null && Number.isSafeInteger(damage) && damage >= 0 ? damage : undefined;
}

// Only the settlement's Boss counter is comparable across the party.
// A missing counter cannot be treated as a player dealing zero damage.
export function teamBossDamage(players: readonly { bossDamage?: number }[]) {
  let total = 0;
  for (const player of players) {
    const damage = bossDamageValue(player.bossDamage);
    if (damage == null) return;
    total += damage;
  }
  if (Number.isSafeInteger(total) && total > 0) return total;
}

export function reportBossTotal(report: ReplayResult) {
  if (isCooperativeReplay(report.meta.modeId, report.players.length) && hasCompleteRoster(report)) {
    return teamBossDamage(report.players);
  }
}

export function replayPerspective(modeId: number, playerCount?: number) {
  const mode = matchMode(modeId, gameCatalog.modes);
  if (mode === 'tutorial') return '新手教学';
  if (mode === 'solo') return '单人模式';
  if (mode === 'practice') return '对战练习';
  if (mode === 'team') return '组队竞技';
  if (mode === 'individual' && (playerCount == null || playerCount >= 2)) return '竞技对局';
  if (mode !== 'pve') return '对局复盘';
  if (modeId === 6 || modeId === 10) return '单人挑战';
  if (modeId === 13) return '角色试用';
  if (modeId === 9) return playerCount != null && playerCount >= 2 ? '合作练习' : '通关练习';
  return isCooperativeReplay(modeId, playerCount ?? 0) ? '合作通关' : '通关挑战';
}

export function replayRoundLabel(rounds: number) {
  return rounds > 0 ? rounds + ' 轮' : '未记录正式轮数';
}

export function replayReportPerspective(report: ReplayResult) {
  const complete = hasCompleteRoster(report);
  const perspective = replayPerspective(report.meta.modeId, complete ? report.players.length : 0);
  return complete ? perspective : `${perspective} · 仅含已记录成员`;
}

export function isReplayPayment(source?: string) {
  return /^(?:(?:远程|卡牌|普通|本地)?商店)?代付$/.test(source?.trim() ?? '');
}

export function individualRank(report: ReplayResult, p: ReplayPlayerReport) {
  const { rank } = p;
  if (rank == null || !isIndividualContest(report.meta.modeId, report.players.length) ||
      !hasCompleteRoster(report)) return undefined;
  return uniquePlacement(rank, report.players)?.id === p.id ? rank : undefined;
}

export function replayChampion(report: ReplayResult) {
  const first = report.players.find(p => p.rank === 1);
  return first?.label?.trim() && individualRank(report, first) === 1 ? first : undefined;
}

/** A public replay has no viewer-relative result. Only PVE reports use the clear flag. */
export function replayOutcome(report: ReplayResult) {
  const { meta, players } = report;
  const mode = replayMode(meta.modeId, players.length);
  const win: unknown = meta.win;
  if (mode === 'pve' && (typeof win === 'boolean' || win === 0 || win === 1)) {
    return win
      ? { label: '通关胜利', tone: 'win' }
      : { label: '未能通关', tone: 'loss' };
  }
  const champion = replayChampion(report);
  if (champion) return { label: champion.label.trim() + ' 夺冠', tone: 'win' };
  return { label: '对局结束', tone: 'neutral' };
}

export function playerColor(slot: number): string {
  return PLAYER_COLORS[Math.max(0, (slot - 1) % PLAYER_COLORS.length)];
}

export function playerSeatColor(
  player: Pick<ReplayPlayerReport, 'slot' | 'label'> | undefined,
  fallbackSlot = 1,
): string {
  if (player) {
    const match = /^P(\d+)$/i.exec(player.label || '');
    if (match) return playerColor(Number(match[1]));
    if (player.slot >= 1 && player.slot <= 4) return playerColor(player.slot);
  }
  return playerColor(fallbackSlot);
}

export function formatDuration(sec: number): string {
  if (!Number.isFinite(sec) || sec <= 0) return '—';
  const total = Math.round(sec);
  const mins = Math.floor(total / 60);
  const rem = total % 60;
  if (mins <= 0) return `${rem} 秒`;
  if (rem === 0) return `${mins} 分钟`;
  return `${mins} 分 ${rem} 秒`;
}

export function formatTime(ts: number): string {
  if (!ts) return '—';
  const d = new Date(ts > 1e12 ? ts : ts * 1000);
  if (Number.isNaN(d.getTime())) return '—';
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getMonth() + 1}/${d.getDate()} ${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

export function formatInt(v: number | null | undefined): string {
  if (v == null || !Number.isFinite(v)) return '—';
  return Math.round(v).toLocaleString('zh-CN');
}

export function formatSignedInt(v: number | null | undefined): string {
  if (v == null || !Number.isFinite(v)) return '—';
  const n = Math.round(v);
  if (n > 0) return `+${n.toLocaleString('zh-CN')}`;
  return n.toLocaleString('zh-CN');
}

export function formatPercent(v: number | null | undefined): string {
  if (v == null || !Number.isFinite(v)) return '无机会';
  return `${Math.round(v)}%`;
}

export function formatRatio(v: number | null | undefined): string {
  if (v == null || !Number.isFinite(v)) return '—';
  return v.toFixed(2);
}

export function playerSummaryLine(players: ReplayPlayerReport[]): string {
  return players.map((p) => `${p.label} ${p.heroName}·${p.nick}`).join(' / ');
}

export function heroImageKey(heroId: number, seed: number | string = heroId): string {
  return pickStaticEmoteAsset(heroId, seed);
}

export function heroDisplayName(player: ReplayPlayerReport): string {
  return player.heroName || characterName(player.heroId);
}

const replayHeroes = new Map(gameCatalog.characters.filter(c => !isPreviewCharacter(c)).map(c => [c.id, c.name.trim()]));

// Shared recaps use catalog names only. Check duplicates across the whole
// roster, even when only one copy of a hero participated in this moment.
export function replayActor(player: ReplayPlayerReport, roster: readonly ReplayPlayerReport[], fallback = '未识别角色') {
  const hero = replayHeroes.get(player.heroId);
  const copies = hero ? roster.filter(p => replayHeroes.get(p.heroId) === hero) : [];
  if (hero && copies.length <= 1) return hero;
  const seat = /^P([1-9]\d?)$/.exec(player.label)?.[1];
  if (seat && roster.filter(p => p.label === player.label).length === 1) {
    return hero ? hero + '（' + seat + ' 号位）' : seat + ' 号位';
  }
  if (!hero) return fallback;
  // A legacy alias is not a trusted seat. Number identical characters in
  // stable order without claiming an unverified position on the board.
  copies.sort((a, b) => a.slot - b.slot || a.id.localeCompare(b.id));
  const index = copies.findIndex(p => p.id === player.id);
  return index < 0 ? hero : hero + '（同名 ' + (index + 1) + '）';
}

type CatalogCardLite = (typeof gameCatalog.cards)[number];

const cardIndex = new Map<number, CatalogCardLite>(
  (gameCatalog.cards || []).map((c) => [c.id, c]),
);

const chipIndex = new Map<number, { id: number; name: string; image?: string; quality?: number }>(
  (((gameCatalog as unknown as { chips?: Array<{ id: number; name: string; image?: string; quality?: number }> }).chips) || []).map((c) => [c.id, c]),
);

export function lookupCard(cardId: number): { id: number; name: string; description?: string; image?: string } {
  return cardIndex.get(cardId) || { id: cardId, name: `卡牌 #${cardId}` };
}

export function validChipChoice({ chosen, chosenId }: Pick<ReplayChipEvent, 'chosen' | 'chosenId'>) {
  return Number.isSafeInteger(chosen.id) && chosen.id > 0 && (chosenId == null || chosenId === chosen.id);
}

export function lookupChip(chipId: number, fallback?: ReplayChipInfo): ReplayChipInfo {
  const fromCatalog = chipIndex.get(chipId);
  if (fallback) {
    return {
      ...fallback,
      image: fallback.image || fromCatalog?.image,
      quality: fallback.quality || fromCatalog?.quality,
    };
  }
  return {
    id: chipId,
    name: fromCatalog?.name || `筹码 #${chipId}`,
    image: fromCatalog?.image,
    quality: fromCatalog?.quality,
  };
}

const KIND_META: Record<string, { label: string; tone: string }> = {
  init: { label: '对局开始', tone: 'neutral' },
  turn: { label: '角色行动', tone: 'info' },
  roll: { label: '掷骰', tone: 'neutral' },
  move: { label: '移动', tone: 'info' },
  shop: { label: '商店', tone: 'gold' },
  transfer: { label: '转账', tone: 'gold' },
  battle: { label: '战斗', tone: 'danger' },
  skill: { label: '技能', tone: 'accent' },
  card: { label: '出牌', tone: 'accent' },
  chip: { label: '筹码', tone: 'ok' },
  mission: { label: '任务', tone: 'ok' },
  event: { label: '事件', tone: 'info' },
  round: { label: '轮次', tone: 'neutral' },
  star: { label: '升星', tone: 'gold' },
};

export function stepKindMeta(kind: string): { label: string; tone: string } {
  return Object.prototype.hasOwnProperty.call(KIND_META, kind) ? KIND_META[kind] : { label: '其他事件', tone: 'neutral' };
}

export function chipQualityTone(quality: string | number | undefined): string {
  // RelicQualityType uses Blue / Purple / Orange. Match complete rarity
  // tokens so the "r" in Purple or Orange cannot turn either one blue.
  if (typeof quality === 'number' && !Number.isInteger(quality)) return 'neutral';
  const q = String(quality ?? '').trim().toLowerCase().replace(/_/g, ' ');
  if (/[金橙]|\b(?:3|orange|gold|golden|ssr|legend|legendary)\b/.test(q)) return 'gold';
  if (/紫|\b(?:2|purple|sr|rare|epic)\b/.test(q)) return 'accent';
  if (/蓝|\b(?:1|blue|r)\b/.test(q)) return 'info';
  return 'neutral';
}
