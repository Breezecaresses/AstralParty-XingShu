import { indexReplayEvidence, normalizeReplaySeats, validMissionCompletion } from './replayEvidence.ts';
import type {
  ReplayAnalysisReport, ReplayChipInfo, ReplayPlayerReport, ReplayRoundEconomyItem,
  ReplayRoundTrendItem, ReplayStep, ReplaySummaryReport,
} from './webCloudClient.ts';

export { validMissionCompletion };

const record = (v: unknown): v is Record<string, unknown> =>
  v != null && typeof v === 'object' && !Array.isArray(v);
const text = (v: unknown) => typeof v === 'string';
const integer = (v: unknown) => Number.isSafeInteger(v);
const optionalNumber = (v: unknown) => v == null || Number.isFinite(v);
const optionalText = (v: unknown) => v == null || text(v);
const optionalFlag = (v: unknown) => v == null || typeof v === 'boolean' || v === 0 || v === 1;
const optionalId = (v: unknown) => v == null || text(v) || integer(v);
const list = <T>(v: T[], valid: (item: T) => boolean) => Array.isArray(v) && v.every(valid);
const chip = (c: ReplayChipInfo) => !!c && integer(c.id) && text(c.name) &&
  (optionalNumber(c.quality) || text(c.quality)) &&
  [c.qualityName, c.desc, c.description, c.tag, c.image].every(optionalText);
// The overview's round selector allocates from these values.
const round = (n: number) => integer(n) && n >= 0 && n <= 10_000;
const trendFields = ['totalDamage', 'killCount', 'totalGold', 'movePoint', 'totalInjured', 'totalDie', 'treatmentScore'];
const economyFields = ['monster', 'transfer', 'chip', 'other', 'out', 'net'];
const stats = (fields: string[]) => (row: { round: number; players: object; label?: string }) =>
  !!row && round(row.round) && optionalText(row.label) && record(row.players) &&
  Object.values(row.players).every(value => record(value) && fields.every(key => optionalNumber(value[key])));

function invalid(): never {
  throw new Error('回放数据不完整或格式异常，请重新获取或选择其他对局。');
}

// Some older reports use 0/1 booleans. React renders the zero in `flag && <Badge/>`.
function flags<T extends object>(source: T, ...keys: (keyof T)[]): T {
  let result = source;
  for (const key of keys) {
    const value: unknown = source[key];
    if (value !== 0 && value !== 1) continue;
    if (result === source) result = { ...source };
    Object.assign(result, { [key]: value === 1 });
  }
  return result;
}

// Each round is a snapshot, not an additional transaction. Coalesce sparse updates
// per field. A conflict stays unknown even if another copy of a value follows.
export function mergeReplayRounds<T extends ReplayRoundTrendItem | ReplayRoundEconomyItem>(rows: T[]): T[] {
  if (rows.every((row, i) => !i || rows[i - 1].round < row.round)) return rows;
  const groups = new Map<number, T[]>();
  for (const row of rows) {
    const group = groups.get(row.round);
    if (group) group.push(row);
    else groups.set(row.round, [row]);
  }
  return [...groups.values()].sort((a, b) => a[0].round - b[0].round).map(group => {
    if (group.length === 1) return group[0];
    const players = new Map<string, Map<string, number | null>>();
    for (const row of group) {
      for (const [id, stats] of Object.entries(row.players)) {
        let merged = players.get(id);
        if (!merged) {
          merged = new Map();
          players.set(id, merged);
        }
        for (const [field, value] of Object.entries(stats)) {
          if (typeof value !== 'number' || !Number.isFinite(value)) continue;
          if (!merged.has(field)) merged.set(field, value);
          else if (merged.get(field) !== value) merged.set(field, null);
        }
      }
    }
    const byId = Object.fromEntries(Array.from(players, ([id, values]) => [id, Object.fromEntries(values)]));
    return { ...group[0], players: byId };
  });
}

const damageBreakdownFields = ['combat', 'chip', 'skill', 'card', 'other'];
const damageBreakdown = (v: unknown) =>
  v == null || (record(v) && damageBreakdownFields.every(key => optionalNumber(v[key])));
const chipDamageDetail = (d: { id: number; name: string; damage: number }) =>
  !!d && integer(d.id) && text(d.name) && optionalNumber(d.damage);
const battleStatsFields = ['attackCount', 'defendCount', 'fightBackCount', 'dodgeAttempts', 'dodgeSuccesses', 'atkDiceAvg', 'defDiceAvg', 'diceOneCount', 'diceSixCount'];
const battleStats = (v: unknown) =>
  v == null || (record(v) && battleStatsFields.every(key => optionalNumber(v[key])));
const killMonsterItem = (k: { id: number; name: string; count: number }) =>
  !!k && integer(k.id) && text(k.name) && optionalNumber(k.count);
const supportSynergyItem = (s: { kind: string; label: string; count: number; equivAtk: number; points: number; detail?: string }) =>
  !!s && text(s.kind) && text(s.label) && optionalNumber(s.count) && optionalNumber(s.equivAtk) && optionalNumber(s.points) && optionalText(s.detail);
const supportSynergyTarget = (t: { pid: string; name: string; heroName?: string; equivAtk: number; cureStacks: number; cardsGiven: number; points: number; summary: string }) =>
  !!t && text(t.pid) && text(t.name) && optionalText(t.heroName) && optionalText(t.summary) &&
  [t.equivAtk, t.cureStacks, t.cardsGiven, t.points].every(optionalNumber);
const supportSynergy = (v: unknown) =>
  v == null || (record(v) &&
    [v.points, v.equivAtk, v.cureStacks, v.badgeCureStacks, v.aPotionTriggers, v.cardsGiven,
      v.shieldControl, v.movePoints, v.hasteCount, v.teamDebuffHits, v.starlightGiven, v.economyBonus].every(optionalNumber) &&
    (v.items == null || list(v.items as never[], supportSynergyItem)) &&
    (v.byTarget == null || list(v.byTarget as never[], supportSynergyTarget)));
const playerRating = (v: unknown) =>
  v == null || (record(v) &&
    [v.version, v.score, v.balanced, v.offense, v.support, v.supportWork, v.buffPoints, v.deathPenalty].every(optionalNumber) &&
    optionalText(v.track) && optionalText(v.trackLabel) && optionalFlag(v.mvp));

// Older summaries omit some counters and may serialize UIDs as strings. Validate provided
// values before they reach JSX, arithmetic or the export templates, without fabricating zeros.
function settlement(p: ReplayPlayerReport & { stars?: number; battleDiceSixCount?: number }) {
  return !!p && text(p.id) && !!p.id && text(p.label) && text(p.nick) && text(p.heroName) &&
    integer(p.heroId) && integer(p.slot) && optionalId(p.pid) && optionalFlag(p.finalKillBoss) &&
    optionalText(p.maxHitTarget) &&
    [p.level, p.initGold, p.rank, p.pkDamageMax, p.maxHitStepIndex, p.maxHitRound,
      p.killCount, p.totalDamage, p.realDamage, p.chipDamage,
      p.taskMonsterDamage, p.bossDamage, p.totalDie, p.totalInjured, p.treatmentScore,
      p.healGiven, p.healReceived, p.movePoint,
      p.totalGold, p.transferOut, p.transferIn, p.stolenGold, p.starSpend, p.shopSpend, p.chipShopSpend,
      p.rerollCount, p.chipCount, p.useCard, p.useSkill, p.effectCardCount, p.battleCardCount,
      p.actionOverTime, p.goldRelicNum, p.crimeNum, p.pveLevel, p.skinId,
      p.plantCount, p.plantShopBuyCount, p.useCandyCount,
      p.netEconomy, p.conversionRatio,
      p.pre6PayCount, p.pre6OppCount, p.pre6Willingness, p.stars, p.battleDiceSixCount].every(optionalNumber) &&
    damageBreakdown(p.damageBreakdown) &&
    battleStats(p.battleStats) &&
    (p.chipDamageDetails == null || list(p.chipDamageDetails, chipDamageDetail)) &&
    (p.killMonsters == null || list(p.killMonsters, killMonsterItem)) &&
    supportSynergy(p.supportSynergy) &&
    playerRating(p.rating) &&
    list(p.relics, chip);
}

/** Check the envelope and identities before using server data in the UI or local history. */
export function checkReplaySummary<T extends ReplaySummaryReport>(r: T, mid?: string, server?: string): T {
  if (!r || !text(r.replayId) || !r.replayId || !text(r.server) || !r.server ||
      !record(r.meta) || !round(r.meta.rounds) || !integer(r.meta.modeId) ||
      !text(r.meta.mapName) || !text(r.meta.difficultyName) || !text(r.meta.roomMode) || !text(r.meta.version) ||
      !optionalText(r.meta.modeName) || !optionalFlag(r.meta.win) ||
      (r.meta.mutators != null && !list(r.meta.mutators, integer)) ||
      ![r.meta.mapId, r.meta.difficulty, r.meta.durationSec, r.meta.startTime, r.meta.finishTime, r.meta.mapDifficultyId].every(optionalNumber) ||
      !list(r.players, settlement) || r.players.length === 0 || r.players.length > 64 ||
      new Set(r.players.map(p => p.id)).size !== r.players.length) invalid();
  if (mid !== undefined && (r.replayId !== mid || r.server !== server)) {
    throw new Error('返回的对局与请求不匹配，请重新选择回放。');
  }
  const players = normalizeReplaySeats(r.players.map(p => flags(p, 'finalKillBoss')));
  return { ...r, meta: flags(r.meta, 'win'), players };
}

// Keep the event and all unambiguous snapshots. Choosing the first or last copy of a
// duplicate pid could change the apparent star leader when the wire order changes.
function uniqueSnapshots(step: ReplayStep) {
  const seen = new Set<string>();
  const repeated = new Set<string>();
  for (const { pid } of step.players) {
    if (seen.has(pid)) repeated.add(pid);
    seen.add(pid);
  }
  const normalizeMonsters = step.monsters.some(m => typeof m.isBoss === 'number');
  if (!repeated.size && !normalizeMonsters) return step;
  return {
    ...step,
    players: repeated.size ? step.players.filter(p => !repeated.has(p.pid)) : step.players,
    monsters: normalizeMonsters ? step.monsters.map(m => flags(m, 'isBoss')) : step.monsters,
  };
}

// Preserve every array offset. Silently dropping a malformed frame would move all later links.
export function checkReplayReport(r: ReplayAnalysisReport, mid?: string, server?: string) {
  const summary = checkReplaySummary(r, mid, server);
  const { board, transferSummary } = r;
  if (!list(r.players, p => list(p.missedShopRounds, integer)) ||
      !list(r.steps, s => !!s && round(s.round) && integer(s.index) && text(s.kind) && text(s.title) &&
        optionalText(s.detail) && optionalText(s.actorPid) && optionalText(s.targetPid) &&
        list(s.players, p => !!p && text(p.pid) && !!p.pid && integer(p.node) && Number.isFinite(p.hp) &&
          Number.isFinite(p.maxHp) && [p.stars, p.gold, p.atk, p.def].every(Number.isFinite) &&
          list(p.cards, integer) && list(p.relics, integer)) &&
        list(s.monsters, m => !!m && optionalId(m.id) && optionalFlag(m.isBoss) && integer(m.node) && text(m.name) &&
          Number.isFinite(m.hp) && Number.isFinite(m.maxHp))) ||
      !board || !optionalNumber(board.minSpacing) ||
      !list(board.nodes, n => !!n && integer(n.id) && text(n.label) && optionalText(n.icon) &&
        optionalNumber(n.type) && optionalFlag(n.isShop) && optionalFlag(n.isHome) &&
        (n.neighbors == null || list(n.neighbors, integer)) && (n.jumpTo == null || integer(n.jumpTo)) &&
        (n.spawn == null || integer(n.spawn)) &&
        Number.isFinite(n.x) && Number.isFinite(n.y) &&
        [n.gx, n.gy].every(v => v == null || (Number.isFinite(v) && Math.abs(v) <= 10_000))) ||
      board.nodes.length > 10_000 || new Set(board.nodes.map(n => n.id)).size !== board.nodes.length ||
      !list(board.edges, edge => Array.isArray(edge) && edge.length === 2 && edge.every(integer))) invalid();

  if (!list(r.roundTrends, stats(trendFields)) || !list(r.roundEconomy, stats(economyFields)) ||
      !list(r.chipEvents, e => !!e && round(e.round) && text(e.pid) && chip(e.chosen) &&
        [e.playerLabel, e.playerName, e.source].every(optionalText) &&
        [e.order, e.rerollCount, e.chosenId].every(optionalNumber) &&
        list(e.pools, pool => list(pool, chip))) ||
      !list(r.transfers, t => !!t && round(t.round) && text(t.fromPid) && text(t.toPid) &&
        [t.fromLabel, t.fromName, t.toLabel, t.toName, t.source].every(optionalText) && integer(t.amount) &&
        [t.index, t.stepIndex].every(optionalNumber)) ||
      !transferSummary || ![transferSummary.count, transferSummary.totalGold, transferSummary.missedCount, transferSummary.opportunityCount]
        .every(optionalNumber) || !list(transferSummary.opportunities, o =>
        !!o && round(o.round) && text(o.pid) && list(o.reachableShops, integer) &&
        [o.playerLabel, o.playerName].every(optionalText) && [o.gold, o.roll, o.fromNode].every(optionalNumber) &&
        [o.openedShop, o.transferred, o.paid, o.missedShop, o.isRemote].every(optionalFlag)) ||
      !list(r.missions, m => !!m && optionalId(m.id) && text(m.title) && optionalFlag(m.isMonsterMission) &&
        (m.damageByPlayer == null || (record(m.damageByPlayer) && Object.values(m.damageByPlayer).every(optionalNumber))) &&
        [m.appearedRound, m.completedRound, m.progress, m.total].every(optionalNumber)) ||
      (r.starEvents != null && !list(r.starEvents, s => !!s && round(s.round) && text(s.pid) && optionalNumber(s.stars))) ||
      (r.deathEvents != null && !list(r.deathEvents, d => !!d && round(d.round) && text(d.pid) && optionalText(d.killerName) && optionalFlag(d.isSelf))) ||
      (r.battles != null && !list(r.battles, b => !!b && round(b.round) && integer(b.stepIndex) &&
        [b.attackerPid, b.attackerName, b.defenderPid, b.defenderName, b.battleId].every(optionalText) &&
        [b.index, b.atkRoll, b.atkTotal, b.defRoll, b.defTotal, b.damage, b.rawDamage, b.dropGold].every(optionalNumber) &&
        [b.attackerIsPlayer, b.defenderIsPlayer, b.isFightBack, b.isPursuit, b.dodge, b.dodgeSuccess, b.killed].every(optionalFlag) &&
        (b.atkCards == null || list(b.atkCards, text)) && (b.defCards == null || list(b.defCards, text)))) ||
      (r.matchEvents != null && !list(r.matchEvents, e => !!e && round(e.round) && integer(e.stepIndex) &&
        text(e.kind) && text(e.title) && [e.actorPid, e.detail].every(optionalText) &&
        [e.eventId, e.state].every(optionalNumber))) ||
      !list(r.highlights, text)) invalid();
  const aliases = new Map(summary.players.filter((p, i) => p.label !== r.players[i].label).map(p => [p.id, p.label]));
  const withAlias = <T extends { pid: string; playerLabel: string }>(e: T): T =>
    aliases.has(e.pid) ? { ...e, playerLabel: aliases.get(e.pid)! } : e;
  // With no positive settlement length, keep observations corroborated by
  // board frames. Do not invent a final round for wins, streaks or highlights.
  const observed = r.meta.rounds === 0 ? new Set(r.steps.map(s => s.round)) : undefined;
  const inRange = (row: { round: number }) => row.round <= r.meta.rounds || observed?.has(row.round);
  return indexReplayEvidence({
    ...summary,
    board: { ...board, nodes: board.nodes.map(n => flags(n, 'isHome', 'isShop')) },
    steps: r.steps.map(uniqueSnapshots),
    // Keep setup counters as baselines, but ignore rows beyond settlement.
    // Never filter the board steps, since links refer to their original offsets.
    roundTrends: mergeReplayRounds(r.roundTrends.filter(inRange)),
    roundEconomy: mergeReplayRounds(r.roundEconomy.filter(inRange)),
    chipEvents: r.chipEvents.filter(inRange)
      .map(e => withAlias(e.chosenId == null ? { ...e, chosenId: e.chosen.id } : e)),
    transfers: aliases.size ? r.transfers.map(t => ({
      ...t, fromLabel: aliases.get(t.fromPid) ?? t.fromLabel, toLabel: aliases.get(t.toPid) ?? t.toLabel,
    })) : r.transfers,
    transferSummary: { ...transferSummary, opportunities: transferSummary.opportunities.map(o =>
      withAlias(flags(o, 'openedShop', 'transferred', 'paid', 'missedShop', 'isRemote'))) },
    missions: r.missions.map(item => {
      const m = flags(item, 'isMonsterMission');
      return m.completedRound && !validMissionCompletion(m, r.meta.rounds) ? { ...m, completedRound: null } : m;
    }),
  }, r);
}
