import type { ReplayAnalysisReport, ReplayPlayerReport } from '../../../shared/webCloudClient.ts';
import { mergeReplayRounds, validMissionCompletion } from '../../../shared/replayReport.ts';
import { hasCompleteRoster, replayMissions } from '../../../shared/replayEvidence.ts';
import { formatInt, formatSignedInt, isCooperativeReplay, replayActor, replayChampion, replayMode, teamBossDamage } from './replayShared.ts';
import { increments, roundValues } from './replayCounters.ts';
import { analyzeReplayTransfers, type FundingTimeline } from './replayTransfers.ts';

export interface ReplayMoment {
  kind: 'comeback' | 'damage' | 'economy' | 'multi' | 'turning' | 'burst' | 'support' | 'teamDamage' | 'teamEconomy' | 'teamBurst';
  title: string;
  detail: string;
  player?: ReplayPlayerReport;
  series?: boolean;
  funding?: FundingTimeline;
  participants?: ReplayPlayerReport[];
  breakdown?: { player: ReplayPlayerReport; damage?: number; net?: number }[];
  round: number;
  stepIndex: number;
  precision: 'round' | 'step';
}

type Peak = { player: ReplayPlayerReport; round: number; value: number };
const count = (n: unknown): n is number => typeof n === 'number' && Number.isSafeInteger(n) && n >= 0;

// Break ties by round and seat, independent of the order of players and rows in the response.
function earlierSeat(a: ReplayPlayerReport, b: ReplayPlayerReport) {
  return a.slot === b.slot ? a.id < b.id : a.slot < b.slot;
}

function choosePeak(best: Peak | undefined, candidate: Peak) {
  if (!best || candidate.value > best.value) return candidate;
  if (candidate.value < best.value) return best;
  if (candidate.round !== best.round) return candidate.round < best.round ? candidate : best;
  return earlierSeat(candidate.player, best.player) ? candidate : best;
}

export function highestHit(players: ReplayPlayerReport[]) {
  // A settlement maximum doesn't by itself tell us when the hit occurred.
  let best: { player: ReplayPlayerReport; value: number } | undefined;
  for (const player of players) {
    const value = player.pkDamageMax;
    if (!count(value) || (player.totalDamage != null && (!count(player.totalDamage) || value > player.totalDamage))) return;
    if (value && (!best || value > best.value || (value === best.value && earlierSeat(player, best.player)))) {
      best = { player, value };
    }
  }
  return best;
}

function completeDamageSeries(values: Map<number, number | undefined>, gains: Map<number, number>,
  total: number, rounds: number) {
  return rounds > 0 && (!values.has(0) || values.get(0) === 0) &&
    gains.size === rounds && values.get(rounds) === total;
}

// Missing rounds leave the settlement peak unplaced. A complete series in
// which no round could contain that hit contradicts it. Consider ties separately.
export function unplacedHit(report: ReplayAnalysisReport) {
  const hit = highestHit(report.players);
  if (!hit || !hasCompleteRoster(report)) return;
  const { rounds } = report.meta;
  const rows = mergeReplayRounds(report.roundTrends).filter(row => count(row.round) && row.round <= rounds);
  const tied = report.players.filter(p => p.pkDamageMax === hit.value).sort(bySeat);
  if (tied.some(p => count(p.maxHitStepIndex) && p.maxHitStepIndex < report.steps.length &&
      report.steps[p.maxHitStepIndex].kind === 'battle' &&
      count(report.steps[p.maxHitStepIndex].round) &&
      report.steps[p.maxHitStepIndex].round > 0 && report.steps[p.maxHitStepIndex].round <= rounds)) {
    return;
  }
  for (const player of tied) {
    const values = roundValues(rows, player.id, s => s.totalDamage);
    const gains = increments(values, player.totalDamage);
    if (!completeDamageSeries(values, gains, player.totalDamage, rounds) ||
        [...gains.values()].some(value => value >= hit.value)) return { player, value: hit.value };
  }
}

/** Use existing report data only. Coordinates always refer to the unfiltered board array. */
export function findReplayMoments(report: ReplayAnalysisReport): ReplayMoment[] {
  const { steps, players, meta } = report;
  if (!steps?.length || !players?.length) return [];
  const moments: ReplayMoment[] = [];
  const start = new Map<number, number>();
  const validRound = (round: number) => count(round) && round > 0 && round <= meta.rounds;
  steps.forEach((s, i) => {
    if (validRound(s.round) && !start.has(s.round)) start.set(s.round, i);
  });
  const mode = replayMode(meta.modeId, players.length);
  const complete = hasCompleteRoster(report);
  const cooperative = isCooperativeReplay(meta.modeId, players.length);
  if (mode === 'pve') {
    const mission = missionMoment(report, start, cooperative);
    if (mission) moments.push(mission);
  }
  if (cooperative) {
    const support = supportMoment(report);
    if (support) moments.push(support);
    if (complete) addTeamRounds(report, start, moments);
  } else {
    moments.push(...individualMoments(report, start, complete));
    // Only Standard and Fierce Battle use confirmed individual star-race rules.
    // In particular, teams (11) and gift collection (7) are different.
    if (complete && mode === 'pvp' && (meta.modeId === 1 || meta.modeId === 3)) {
      moments.push(...competitiveMoments(report, start, moments.length === 0));
    }
  }
  return moments.sort((a, b) => a.stepIndex - b.stepIndex);
}

function individualMoments(report: ReplayAnalysisReport, start: ReadonlyMap<number, number>, complete: boolean) {
  const { players, meta } = report;
  const moments: ReplayMoment[] = [];
  const addRound = (peak: Peak, kind: ReplayMoment['kind'], title: string, detail: string) => {
    const stepIndex = start.get(peak.round);
    if (stepIndex !== undefined) moments.push({
      kind, title, detail, player: peak.player, round: peak.round, stepIndex, precision: 'round',
    });
  };

  const rows = mergeReplayRounds(report.roundTrends ?? []).filter(row => count(row.round) && row.round <= meta.rounds);
  const economy = mergeReplayRounds(report.roundEconomy ?? []);
  const hit = complete ? highestHit(players) : undefined;
  let coins: Peak | undefined;
  let multi: Peak | undefined;
  let burst: Peak | undefined;
  let exactRound: Peak | undefined;
  let exactStep: { player: ReplayPlayerReport; round: number; stepIndex: number; value: number; target?: string } | undefined;
  for (const player of players) {
    const net = roundValues(economy, player.id, s => s.net);
    for (const [round, value] of net) {
      if (start.has(round) && count(value) && value > 0) coins = choosePeak(coins, { player, round, value });
    }
    const kills = roundValues(rows, player.id, s => s.killCount);
    for (const [round, value] of increments(kills, player.killCount)) {
      if (start.has(round) && value >= 2) multi = choosePeak(multi, { player, round, value });
    }

    if (hit && player.pkDamageMax === hit.value && count(player.maxHitStepIndex) && player.maxHitStepIndex < report.steps.length) {
      const hitStep = report.steps[player.maxHitStepIndex];
      if (hitStep.kind === 'battle' && start.has(hitStep.round)) {
        const candidate = {
          player,
          round: hitStep.round,
          stepIndex: player.maxHitStepIndex,
          value: hit.value,
          target: player.maxHitTarget?.trim() || undefined,
        };
        if (!exactStep || candidate.stepIndex < exactStep.stepIndex ||
            (candidate.stepIndex === exactStep.stepIndex && earlierSeat(candidate.player, exactStep.player))) {
          exactStep = candidate;
        }
      }
    }

    const damage = roundValues(rows, player.id, s => s.totalDamage);
    const gains = increments(damage, player.totalDamage);
    let possibleRound: number | undefined;
    let candidates = 0;
    for (const [round, value] of gains) {
      if (start.has(round) && value > 0) burst = choosePeak(burst, { player, round, value });
      // Check every tied leader, including rounds that have no matching board step.
      if (hit && player.pkDamageMax === hit.value && value >= hit.value) {
        possibleRound = round;
        candidates++;
      }
    }
    // A nonzero opening balance may already include the largest hit.
    if (hit && candidates === 1 && possibleRound !== undefined && start.has(possibleRound) &&
        completeDamageSeries(damage, gains, player.totalDamage, meta.rounds)) {
      exactRound = choosePeak(exactRound, { player, round: possibleRound, value: hit.value });
    }
  }
  if (coins) addRound(coins, 'economy', '单轮经济', `个人单轮净经济 +${coins.value} 星币`);
  if (multi) addRound(multi, 'multi', '同轮多次击倒', `击倒 ${multi.value} 次，含怪物`);
  if (exactStep) {
    moments.push({
      kind: 'damage',
      title: '最强一击',
      detail: exactStep.target ? `全场单次最高伤害 ${exactStep.value} 点（目标：${exactStep.target}）` : `全场单次最高伤害 ${exactStep.value} 点`,
      player: exactStep.player,
      round: exactStep.round,
      stepIndex: exactStep.stepIndex,
      precision: 'step',
    });
  } else if (exactRound) addRound(exactRound, 'damage', '最强一击', `全场单次最高伤害 ${exactRound.value} 点`);
  else if (burst) addRound(burst, 'burst', '单轮爆发', `单轮输出 ${burst.value} 点伤害`);

  return moments;
}

function missionMoment(report: ReplayAnalysisReport,
  start: ReadonlyMap<number, number>, cooperative: boolean): ReplayMoment | undefined {
  const { meta, steps, players } = report;
  // A completion step contains a title, not a mission id. Only attach players
  // if that title identifies one objective in that round.
  const objectives = new Map<string, ReturnType<typeof replayMissions>>();
  const key = (round: number, title: string) => round + ':' + title;
  for (const m of replayMissions(report)) {
    if (!validMissionCompletion(m, meta.rounds) || !start.has(m.completedRound!)) continue;
    const id = key(m.completedRound!, m.title.trim());
    const group = objectives.get(id);
    if (group) group.push(m);
    else objectives.set(id, [m]);
  }
  if (!objectives.size) return;
  const locations = new Map<string, number | null>();
  steps.forEach((s, i) => {
    if (s.kind !== 'mission') return;
    const name = /^任务完成[：:]\s*(.+)$/.exec(s.title)?.[1].trim();
    if (!name) return;
    const id = key(s.round, name);
    locations.set(id, locations.has(id) ? null : i);
  });

  // Evidence of collaboration first, then a confirmed completion step.
  // Break equal scores by recency, independent of the order of the mission list.
  let best: ReplayMoment | undefined;
  let priority = -1;
  for (const [id, group] of objectives) {
    const objective = group[0];
    const round = objective.completedRound!;
    const position = locations.get(id);
    const contributors = cooperative && group.length === 1 && objective.isMonsterMission
      ? players.filter(p => {
          const damage = objective.damageByPlayer?.[p.id];
          return count(damage) && damage > 0;
        }).sort(bySeat) : [];
    const participants = contributors.length >= 2 ? contributors : undefined;
    const score = (participants ? 2 : 0) + (position != null ? 1 : 0);
    const stepIndex = position ?? start.get(round)!;
    const detail = objective.title.trim() || '本轮完成地图任务';
    if (best && (score < priority || (score === priority &&
        (stepIndex < best.stepIndex || (stepIndex === best.stepIndex && detail >= best.detail))))) continue;
    priority = score;
    best = {
      kind: 'turning', title: participants ? '合力完成任务' : '完成地图任务', round, participants,
      breakdown: participants?.map(player => ({ player, damage: objective.damageByPlayer[player.id]! })),
      detail, stepIndex, precision: position != null ? 'step' : 'round',
    };
  }
  return best;
}

function bySeat(a: ReplayPlayerReport, b: ReplayPlayerReport) {
  return a.slot - b.slot || a.id.localeCompare(b.id);
}

function supportMoment(report: ReplayAnalysisReport): ReplayMoment | undefined {
  const best = analyzeReplayTransfers(report).best;
  if (!best) return;
  const { event, target, review } = best;
  if (best.funding) return {
    kind: 'support', title: '全局升星支援', player: best.from, series: true, funding: best.funding.timeline,
    detail: best.funding.detail, round: event.round, stepIndex: target.position, precision: target.precision,
  };
  const amount = '代付 ' + event.amount + ' 星币';
  return {
    kind: 'support', title: review.title, round: event.round,
    participants: [best.from, best.to], detail: review.short ? amount + ' · ' + review.short : amount,
    stepIndex: target.position, precision: target.precision,
  };
}

// For team sums all seats must be known, including negative net balances
// and real zeros. Never infer a common target or simultaneous attacks.
function addTeamRounds(report: ReplayAnalysisReport, start: ReadonlyMap<number, number>, moments: ReplayMoment[]) {
  const players = [...report.players].sort(bySeat);
  const rows = mergeReplayRounds(report.roundTrends ?? [])
    .filter(row => count(row.round) && row.round <= report.meta.rounds);
  const damage = players.map(p => increments(roundValues(rows, p.id, s => s.totalDamage), p.totalDamage));
  const economy = new Map(mergeReplayRounds(report.roundEconomy ?? []).map(row => [row.round, row.players]));
  // Evaluate the two peaks independently. An event that shares the first
  // recorded step must never disqualify an entire round.
  const peakFor = (kind: 'teamDamage' | 'teamEconomy') => {
    let best: ReplayMoment | undefined;
    let peak = 0;
    for (const [round, stepIndex] of start) {
      const values = players.map((p, i) => kind === 'teamDamage'
        ? damage[i].get(round) : economy.get(round)?.[p.id]?.net);
      if (!values.every((v): v is number => v != null && Number.isSafeInteger(v))) continue;
      const total = values.reduce((sum, v) => sum + v, 0);
      if (!count(total) || total <= peak) continue;
      const contributors = players.filter((_, i) => values[i] > 0);
      if (kind === 'teamDamage' && contributors.length < 2) continue;
      peak = total;
      const base = { kind, stepIndex, round, precision: 'round' } as const;
      best = kind === 'teamDamage'
        ? { ...base, title: '同轮合力输出', participants: contributors,
            breakdown: players.flatMap((player, i) => values[i] > 0 ? [{ player, damage: values[i] }] : []),
            detail: `${contributors.length} 人合计造成 ${total} 点伤害` }
        : { ...base, title: '团队经济', participants: players,
            breakdown: players.map((player, i) => ({ player, net: values[i] })),
            detail: `团队净经济 +${total} 星币` };
    }
    return best;
  };
  const attack = peakFor('teamDamage');
  const income = peakFor('teamEconomy');
  if (attack && income && attack.round === income.round) {
    // Include negative balances in the breakdown even for a non-attacker.
    const breakdown = income.breakdown!.map((row, i) => ({ ...row, damage: damage[i].get(attack.round) }));
    const participants = breakdown.filter(row => row.damage! > 0 || row.net! > 0).map(row => row.player);
    moments.push({ ...attack, kind: 'teamBurst', title: '团队爆发', participants,
      breakdown, detail: attack.detail + ' · ' + income.detail });
  } else {
    if (attack) moments.push(attack);
    if (income) moments.push(income);
  }
}

export function momentBreakdown(moment: ReplayMoment, roster: ReplayPlayerReport[]) {
  return (moment.breakdown ?? []).map(({ player, damage, net }) => ({
    player, name: replayActor(player, roster),
    value: [
      damage != null && formatInt(damage) + ' 点',
      net != null && formatSignedInt(net) + ' 星币',
    ].filter(Boolean).join(' · '),
  }));
}

export function momentParticipants(moment: ReplayMoment, roster: ReplayPlayerReport[]) {
  if (moment.player) return replayActor(moment.player, roster);
  if (moment.breakdown) {
    const values = momentBreakdown(moment, roster).map(row => row.name + ' ' + row.value);
    return (moment.kind === 'turning' ? '任务伤害 · ' : '') + values.join('、');
  }
  return (moment.participants ?? []).map(p => replayActor(p, roster)).join(moment.kind === 'support' ? ' → ' : '、');
}

// Settlement facts have no replay timestamp. Keep them out of the jump list.
export function cooperativeContributions(report: Pick<ReplayAnalysisReport, 'meta' | 'players'>) {
  const { meta, players } = report;
  if (!isCooperativeReplay(meta.modeId, players.length)) return [];
  const complete = hasCompleteRoster(report);
  const notes: string[] = [];
  const healing = players.filter(p => count(p.treatmentScore) && p.treatmentScore > 0)
    .sort(bySeat).map(p => `${replayActor(p, players)} ${formatInt(p.treatmentScore)} 点`);
  if (healing.length) notes.push('治疗量 ' + healing.join('、'));
  const total = complete ? teamBossDamage(players) : undefined;
  if (total) {
    notes.push(`${players.filter(p => p.bossDamage > 0).length} 人对 BOSS 造成 ${formatInt(total)} 点伤害`);
  }
  const finishers = players.filter(p => p.finalKillBoss === true);
  if (complete && finishers.length === 1) notes.push('BOSS 最后一击 · ' + replayActor(finishers[0], players));
  return notes;
}

function competitiveMoments(report: ReplayAnalysisReport, start: ReadonlyMap<number, number>, allowOpening: boolean) {
  const { players, steps, meta } = report;
  const winner = replayChampion(report);
  let previousLeaders: ReplayPlayerReport[] = [];
  let deficit = 0;
  let previousFrame = -1;
  let lastInRange = -1;
  let lastSole: ReplayPlayerReport | undefined;
  let changes = 0;
  let scored = false;
  let observedFromStart = true;
  let finalLead: ReplayMoment | undefined;
  let leadPriority = 0;
  let turning: ReplayMoment | undefined;
  let turningPriority = -1;
  const consider = (change: ReplayMoment, priority: number) => {
    if (priority < turningPriority) return;
    turning = change;
    turningPriority = priority;
  };
  for (const [stepIndex, step] of steps.entries()) {
    if (!start.has(step.round)) continue;
    // A repeated segment can otherwise turn the same takeover into two highlights.
    // Keep the board offsets and independent round stats, but skip lead analysis.
    if (lastInRange >= 0 && step.round < steps[lastInRange].round) return [];
    const adjacent = previousFrame === lastInRange;
    lastInRange = stepIndex;
    const stars = new Map(step.players?.map(p => [p.pid, p.stars]));
    if (stars.size !== step.players?.length || stars.size !== players.length ||
        !players.every(p => count(stars.get(p.id)))) continue;
    // A snapshot after a gap only proves that the lead has changed by then. If every
    // missing frame belongs to this round, point at its start. Never guess across rounds.
    const before = steps[previousFrame]?.round;
    let knownRound = before != null && (before === step.round || before + 1 === step.round);
    for (let i = previousFrame + 1; knownRound && i < stepIndex; i++) {
      if (start.has(steps[i].round) && steps[i].round !== step.round) knownRound = false;
    }
    observedFromStart &&= adjacent && (before == null ? step.round === 1 : knownRound);
    previousFrame = stepIndex;
    const top = Math.max(...players.map(p => stars.get(p.id)!));
    const leaders = players.filter(p => stars.get(p.id) === top);
    // Keep the entire leader set. A tie can exclude the earlier sole leader.
    const opening = !scored && top > 0;
    scored ||= top > 0;
    const prior = previousLeaders;
    previousLeaders = leaders;
    if (!knownRound) {
      deficit = 0;
      lastSole = undefined;
      changes = 0;
    }
    if (winner) deficit = Math.max(deficit, top - stars.get(winner.id)!);
    const player = leaders.length === 1 ? leaders[0] : undefined;
    // A provisional comeback expires on a tie, loss of the lead or a gap.
    if (finalLead && (!adjacent || !knownRound || player !== winner)) {
      consider({ ...finalLead, title: '一度领先' }, leadPriority);
      finalLead = undefined;
    }
    if (!player) continue;
    const exchanged = lastSole != null && lastSole !== player;
    if (exchanged) changes++;
    lastSole = player;
    if (!knownRound || (prior.length === 1 && prior[0] === player)) continue;
    const location = {
      player, round: step.round, stepIndex: adjacent ? stepIndex : start.get(step.round)!,
      precision: adjacent ? 'step' : 'round',
    } as const;
    const firstLead = opening && observedFromStart;
    const brokeTie = !opening && adjacent && prior.length > 1 && prior.includes(player);
    const detail = firstLead ? `率先取得 ${top} 星，独占领先`
      : brokeTie ? `打破并列，以 ${top} 星独占领先`
      : prior.length === 1 && adjacent ? `以 ${top} 星反超${replayActor(prior[0], players, '此前的领先者')}，独占领先`
      : `以 ${top} 星独占领先`;
    const change: ReplayMoment = { ...location, kind: 'turning',
      title: firstLead ? '首次领先' : brokeTie ? '打破并列' : opening || !adjacent ? '独占领先' : '领先易主', detail };
    // A real exchange after repeated lead changes outranks a final-round
    // tie break, then other changes. The opening is a last-resort highlight.
    const priority = opening ? 0 : exchanged && changes >= 2 ? 3 : brokeTie && step.round === meta.rounds ? 2 : 1;
    if (player === winner && deficit >= 2) {
      finalLead = change;
      leadPriority = priority;
    } else {
      consider(change, priority);
    }
  }
  // Only award the final lead we can follow all the way to settlement.
  if (finalLead && previousFrame === lastInRange && steps[previousFrame].round === meta.rounds) {
    const comeback: ReplayMoment = { ...finalLead, kind: 'comeback', title: '绝境翻盘',
      detail: `一度落后 ${deficit} 星，本轮独占领先，最终夺冠` };
    return turning && turningPriority > 0 ? [turning, comeback] : [comeback];
  }
  if (finalLead) consider(finalLead, leadPriority);
  return turning && (turningPriority > 0 || allowOpening) ? [turning] : [];
}
