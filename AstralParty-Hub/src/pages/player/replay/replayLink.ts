import { replayLookupId, validReplayId } from '../../../shared/matchResults.ts';
import { supportsCnLookup } from '../../../shared/playerProfile.ts';
import type {
  ReplayAnalysisReport, ReplayChipEvent, ReplayMissionItem, ReplayPlayerReport, ReplayStep,
} from '../../../shared/webCloudClient.ts';
import type { ReplayHistoryWatch } from './replayHistory.ts';
import type { ReplayMoment } from './replayMoments.ts';
import { replayRoundPositionLabel, rollStepDetails, stepChipName, transferStepDetails } from './replayNavigation.ts';
import { isCooperativeReplay, validChipChoice } from './replayShared.ts';
import { analyzeReplayTransfers } from './replayTransfers.ts';

// Desktop runs on a private WebView origin. Share only the public replay
// route, never the current location, API override, hash, notes or credentials.
const PUBLIC_REPLAY = 'https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/player/replay';
const MAX_ARRAY_LENGTH = 0xffff_ffff;

type LinkMission = Pick<ReplayMissionItem, 'id' | 'title' | 'appearedRound' | 'completedRound'>;
type LinkReport = {
  replayId: string;
  server: string;
  steps?: readonly ReplayStep[];
  meta?: Partial<ReplayAnalysisReport['meta']>;
  players?: readonly (Pick<ReplayPlayerReport, 'id' | 'slot' | 'rank'> & { heroId?: number })[];
  transfers?: ReplayAnalysisReport['transfers'];
  transferSummary?: ReplayAnalysisReport['transferSummary'];
  missions?: readonly LinkMission[];
  chipEvents?: readonly Pick<ReplayChipEvent, 'round' | 'pid' | 'chosen' | 'chosenId'>[];
};
type Resolution = { index: number | null; notice: string };

export function matchReplayPath(platform: string, id: unknown) {
  const mid = replayLookupId(id);
  return mid && supportsCnLookup(platform) ? '/player/replay?mid=' + mid + '&server=cn' : undefined;
}

export function readReplayRoute(params: URLSearchParams) {
  const ids = params.getAll('mid');
  const servers = params.getAll('server');
  const mid = replayLookupId(ids[0]);
  const targeted = params.has('step') || params.has('at') || params.has('moment') || params.has('support');
  const privateLink = targeted || params.getAll('history').includes('off');
  const invalid = ids.length > 1 || servers.length > 1 || (servers.length === 1 && servers[0] !== 'cn') ||
    ((ids.length > 0 || targeted) && !mid);
  return { mid: invalid ? '' : mid, privateLink, invalid };
}

export type ReplayPageRequest = {
  controller: AbortController;
  watch: ReplayHistoryWatch | null;
  autoMid: string | null;
};

/** Reuse only an automatic read of the same replay under the same history policy. */
export function requestForReplayRoute(pending: ReplayPageRequest | null, mid: string, privateLink: boolean) {
  if (!pending) return null;
  if (mid && pending.autoMid === mid && (pending.watch === null) === privateLink &&
      !pending.controller.signal.aborted) return pending;
  pending.controller.abort();
  return null;
}

function isStep(index: number, count: number): boolean {
  return Number.isInteger(count) && count <= MAX_ARRAY_LENGTH &&
    Number.isInteger(index) && index >= 0 && index < count;
}

/** The URL uses zero-based positions in report.steps, including the first frame. */
export function parseReplayStep(raw: string | null, stepCount: number): number | null {
  if (typeof raw !== 'string' || !/^(?:0|[1-9]\d{0,9})$/.test(raw)) return null;
  const index = Number(raw);
  return isStep(index, stepCount) ? index : null;
}

// Match objective names locally. Only a unique numeric game objective and its
// phase may enter the checksum, never a title or a player identifier.
function missionIndex(missions: LinkReport['missions']) {
  const occurrences = new Map<string, LinkMission | null>();
  const titles = new Map<number, string | null>();
  for (const mission of missions ?? []) {
    const title = mission.title.trim();
    if (!title) continue;
    const { id, appearedRound, completedRound } = mission;
    if (Number.isSafeInteger(id) && id > 0) {
      titles.set(id, titles.has(id) && titles.get(id) !== title ? null : title);
    }
    for (const [phase, round] of [['appeared', appearedRound], ['completed', completedRound]] as const) {
      if (round == null || !isStep(round, MAX_ARRAY_LENGTH)) continue;
      const key = JSON.stringify([phase, round, title]);
      // Repeated rows for one occurrence are common. Different IDs or
      // activation windows on the same title make a step ambiguous.
      const previous = occurrences.get(key);
      if (previous === undefined) occurrences.set(key, mission);
      else if (previous && (previous.id !== id || previous.appearedRound !== appearedRound ||
        previous.completedRound !== completedRound)) occurrences.set(key, null);
    }
  }
  return (step: ReplayStep) => {
    const match = /^(任务完成|任务出现|新任务)[：:]\s*(.+)$/.exec(step.title);
    if (!match) return;
    const phase = match[1] === '任务完成' ? 'completed' : 'appeared';
    const title = match[2].trim();
    const item = occurrences.get(JSON.stringify([phase, step.round, title]));
    if (!item || titles.get(item.id) !== title) return;
    if (item.appearedRound != null && (!isStep(item.appearedRound, MAX_ARRAY_LENGTH) ||
        item.appearedRound > step.round)) return;
    return [phase, item.id, item.appearedRound];
  };
}

function publicSeats(players: LinkReport['players']) {
  const seats = new Map<string, number>();
  const used = new Set<number>();
  for (const { id, slot } of players ?? []) {
    if (!id || !Number.isSafeInteger(slot) || slot < 0 || used.has(slot) || seats.has(id)) return new Map<string, number>();
    used.add(slot);
    seats.set(id, slot);
  }
  return seats;
}

// Only known game identifiers enter the marker. In particular, do not read
// a player's private hand, relic list or display name to resolve a chip.
function chipIndex(chips: LinkReport['chipEvents']) {
  const ids = new Map<string, number | null>();
  const key = (round: number, actor: string, name: string) => JSON.stringify([round, actor, name]);
  for (const { round, pid, chosen, chosenId } of chips ?? []) {
    const k = key(round, pid, chosen.name.trim());
    const id = chosen.id;
    const valid = validChipChoice({ chosen, chosenId });
    ids.set(k, valid && (!ids.has(k) || ids.get(k) === id) ? id : null);
  }
  return (step: ReplayStep) => {
    const name = stepChipName(step);
    return name && ids.get(key(step.round, step.actorPid, name));
  };
}

const starRace = (report: LinkReport) => report.meta?.modeId === 1 || report.meta?.modeId === 3;
const leadMoment = (kind?: string) => kind === 'comeback' || kind === 'turning';
const cooperative = (report: LinkReport) => isCooperativeReplay(report.meta?.modeId ?? 0, report.players?.length ?? 0);

function seatStars(step: ReplayStep, seats: ReadonlyMap<string, number>) {
  const stars = (step.players ?? []).map(p => [seats.get(p.pid), p.stars]).sort();
  if (!seats.size || stars.length !== seats.size ||
      stars.some(([slot, n]) => slot == null || n == null || !Number.isSafeInteger(n) || n < 0) ||
      new Set(stars.map(([slot]) => slot)).size !== seats.size) return null;
  return stars;
}

// Evaluate in playback order, once per report. The same final star totals
// can be an overtake in one parse and an unchanged lead in another.
function eventEvidence(report: LinkReport) {
  const mission = missionIndex(report.missions);
  const chip = chipIndex(report.chipEvents);
  const seats = publicSeats(report.players);
  const race = starRace(report);
  const winners = report.players?.filter(p => p.rank === 1);
  const winner = winners?.length === 1 ? seats.get(winners[0].id) : null;
  let prior: ReturnType<typeof seatStars> = null;
  return (step: ReplayStep) => {
    const fields: unknown[] = [];
    // Out-of-match frames keep their offsets but cannot interrupt a valid lead change.
    if (report.meta?.rounds != null && step?.round > report.meta.rounds) return null;
    if (!isStep(step?.round, MAX_ARRAY_LENGTH) || !step.kind) {
      prior = null;
      return null;
    }
    if (race || step.kind === 'star') {
      const before = prior;
      prior = seatStars(step, seats);
      if (!prior) return null;
      fields.push(prior);
      if (race) fields.push(report.meta?.modeId, winner, before);
    }
    if (step.kind === 'mission') {
      const objective = mission(step);
      if (!objective) return null;
      fields.push(...objective);
    } else if (step.kind === 'transfer') {
      const transfer = transferStepDetails(step);
      const from = seats.get(step.actorPid);
      const to = seats.get(step.targetPid);
      if (!transfer || from == null || to == null) return null;
      fields.push(from, to, transfer.source, transfer.amount);
    } else if (step.kind === 'roll') {
      const roll = rollStepDetails(step);
      const actor = seats.get(step.actorPid);
      if (!roll || actor == null) return null;
      fields.push(actor, roll.roll, roll.fromNode, roll.gold);
    } else if (step.kind === 'chip') {
      const id = chip(step);
      const actor = seats.get(step.actorPid);
      if (!id || actor == null) return null;
      fields.push(actor, id);
    }
    return fields;
  };
}

// A position can change when the parser adds or removes events. Only include
// public game state and verified event facts. This detects drift, not forgery.
function stepMarker(replayId: string, step: ReplayStep, evidence: unknown[] | null): string | null {
  if (!evidence) return null;
  const players = (step.players ?? []).map(p => [
    p.node, p.hp, p.gold, p.stars, p.pid === step.actorPid, p.pid === step.targetPid,
  ]).sort();
  const monsters = (step.monsters ?? []).map(m => [m.node, m.hp]).sort();
  return step.round + '.' + markerCode([replayId, step.round, step.kind, players, monsters, ...evidence]);
}

function markerCode(fields: unknown[]) {
  const data = JSON.stringify(fields);
  let hash = 2166136261;
  for (let i = 0; i < data.length; i++) hash = Math.imul(hash ^ data.charCodeAt(i), 16777619);
  return (hash >>> 0).toString(36);
}

// The same initial payment can anchor a different series (or a tactical
// return). Bind the assessment separately so ordinary step links stay stable.
// Only public seats, characters and game actions enter the marker, never
// account IDs, localized text, inferred scores or unstable frame offsets.
function supportMarker(report: LinkReport, position: number) {
  if (!report.steps || !report.chipEvents || !report.transfers || !report.transferSummary ||
      !report.players?.every(p => Number.isSafeInteger(p.heroId)) || !report.meta?.rounds) return;
  const best = analyzeReplayTransfers(report as ReplayAnalysisReport).best;
  if (!best || best.target.position !== position || best.target.precision !== 'step') return;
  const { event, from, to, funding, evidence } = best;
  const key = [report.replayId, report.meta.modeId, from.slot, from.heroId, to.slot, to.heroId, event.round, event.amount];
  if (funding) {
    // Items are already ordered by their verified playback positions.
    const items = Array.from(funding.items, ([t, { play, stars, round, needed }]) =>
      [play.to.slot, play.to.heroId, t.round, t.source.trim(), t.amount, stars, round, needed]);
    return '1.' + markerCode([...key, 'series', items]);
  }
  const { relay, upgrade, ownUpgrade } = evidence;
  if (relay && to.heroId === 101) {
    const recipient = report.players.find(p => p.id === relay.toPid);
    if (!recipient) return;
    return '1.' + markerCode([...key, 'relay', recipient.slot, recipient.heroId, relay.round, relay.amount]);
  }
  if (upgrade?.stars === 1) return '1.' + markerCode([...key, 'first', upgrade.refund, ownUpgrade]);
}

// Reports are immutable. Index each report once, without keeping evicted
// reports alive. A null position means the marker is ambiguous in this report.
type StepIndex = {
  replayId: string;
  markers: (string | null)[];
  positions: Map<string, number | null>;
  first: Map<number, number>;
};
const indexes = new WeakMap<LinkReport, StepIndex>();

function indexSteps(report: LinkReport): StepIndex {
  const { replayId, steps = [] } = report;
  const cached = indexes.get(report);
  if (cached?.replayId === replayId && cached.markers.length === steps.length) return cached;
  const evidence = eventEvidence(report);
  const positions = new Map<string, number | null>();
  const first = new Map<number, number>();
  const markers = steps.map((step, position) => {
    if (!first.has(step.round)) first.set(step.round, position);
    const marker = stepMarker(replayId, step, evidence(step));
    if (marker) positions.set(marker, positions.has(marker) ? null : position);
    return marker;
  });
  const index = { replayId, positions, first, markers };
  indexes.set(report, index);
  return index;
}

export function buildReplayShare(report: LinkReport, stepIndex?: number, roundOnly = false, moment?: ReplayMoment['kind']) {
  if (report.server !== 'cn' || !validReplayId(report.replayId)) return null;
  const url = new URL(PUBLIC_REPLAY);
  url.searchParams.set('mid', report.replayId);
  url.searchParams.set('server', report.server);
  url.searchParams.set('history', 'off');
  if (stepIndex !== undefined) {
    if (!report.steps || !isStep(stepIndex, report.steps.length)) return null;
    const { markers, positions, first } = indexSteps(report);
    const marker = markers[stepIndex];
    const { round, kind } = report.steps[stepIndex];
    if (report.meta?.rounds != null && round > report.meta.rounds) return null;
    if (!marker && (!kind || !isStep(round, MAX_ARRAY_LENGTH))) return null;
    // v2 distinguishes a verified unique source event from a whole round.
    // If a later parser removes a duplicate it cannot turn that round into a false match.
    roundOnly ||= !marker || positions.get(marker) === null;
    const support = !roundOnly && kind === 'transfer' && moment === 'support' && cooperative(report);
    const assessment = support ? supportMarker(report, stepIndex) : undefined;
    if (support && !assessment) roundOnly = true;
    url.searchParams.set('step', String(roundOnly ? first.get(round) : stepIndex));
    url.searchParams.set('at', '2.' + (roundOnly ? round : marker));
    if (!roundOnly && starRace(report) && moment && leadMoment(moment)) url.searchParams.set('moment', moment);
    if (assessment) {
      url.searchParams.set('moment', 'support');
      url.searchParams.set('support', assessment);
    }
  }
  return { url: url.href, roundOnly };
}

export function buildReplayLink(report: LinkReport, stepIndex?: number): string | null {
  return buildReplayShare(report, stepIndex)?.url ?? null;
}

/** Resolve once per incoming link, after checking the replay and server. */
export function resolveReplayStep(
  report: LinkReport, params: URLSearchParams,
  moments: readonly Pick<ReplayMoment, 'kind' | 'stepIndex' | 'precision'>[] = [],
): Resolution {
  const positions = params.getAll('step');
  const markers = params.getAll('at');
  const requestedMoments = params.getAll('moment');
  const assessments = params.getAll('support');
  if (!positions.length && !markers.length && !requestedMoments.length && !assessments.length) return { index: null, notice: '' };
  const invalid = { index: null, notice: '链接中的回放步骤无效，已打开本局总览。' };
  if (assessments.length && (assessments.length !== 1 || requestedMoments[0] !== 'support' ||
      !/^1\.(?:0|[1-9a-z][0-9a-z]{0,6})$/.test(assessments[0]) ||
      parseInt(assessments[0].slice(2), 36) > 0xffff_ffff)) return invalid;
  const steps = report.steps ?? [];
  // An old offset may now be beyond the end of a shorter report.
  const requested = parseReplayStep(positions[0], MAX_ARRAY_LENGTH);
  if (positions.length !== 1 || requested === null || markers.length > 1 ||
      (requestedMoments.length && (requestedMoments.length !== 1 ||
        (!leadMoment(requestedMoments[0]) && requestedMoments[0] !== 'support') || !markers.length))) return invalid;
  const atRound = (index: number, message: string): Resolution => {
    const step = steps[index];
    const label = replayRoundPositionLabel(step) === '轮初' ? '开头' : '首条记录';
    return { index, notice: `${message}，已定位到第 ${step.round} 轮${label}。` };
  };
  if (!markers.length) {
    const step = steps[requested];
    if (step && report.meta?.rounds != null && step.round > report.meta.rounds) return invalid;
    if (step && (starRace(report) || ['mission', 'transfer', 'star', 'chip', 'roll'].includes(step.kind))) {
      const first = indexSteps(report).first.get(step.round);
      return first === undefined ? invalid : atRound(first,
        step.kind === 'mission' ? '旧链接无法确认任务状态' : '旧链接无法确认原事件');
    }
    return requested < steps.length
      ? { index: requested, notice: '旧链接仅记录了步骤编号，无法确认是否仍是原来的事件。' }
      : invalid;
  }
  const match = /^([12])\.(0|[1-9]\d{0,9})(?:\.([0-9a-z]{1,7}))?$/.exec(markers[0]);
  if (!match || (match[1] === '1' && !match[3])) return invalid;
  if (requestedMoments.length && (match[1] !== '2' || !match[3])) return invalid;
  const round = Number(match[2]);
  if (report.meta?.rounds != null && round > report.meta.rounds) return invalid;
  const index = indexSteps(report);
  const first = index.first.get(round);
  if (first === undefined) return { index: null, notice: '未找到分享的轮次，已打开本局总览。' };
  if (!match[3]) return atRound(first, '链接仅分享了轮次');
  const found = index.positions.get(round + '.' + match[3]);
  if (found === null) return atRound(first, '该轮有多个相似事件');
  if (found === undefined) return atRound(first, '未找到分享的事件');
  if (requestedMoments.length) {
    const support = requestedMoments[0] === 'support';
    const sameMode = support ? cooperative(report) && steps[found].kind === 'transfer' : starRace(report);
    if (support && sameMode && !assessments.length) {
      return { index: found, notice: '旧链接仅能核实这笔转账，无法确认原来的支援名场面。' };
    }
    if (!sameMode || !moments.some(m => m.stepIndex === found && m.precision === 'step' && m.kind === requestedMoments[0]) ||
        (support && supportMarker(report, found) !== assessments[0])) {
      return atRound(first, support ? '当前解析无法确认原来的支援名场面' : '当前解析无法确认原来的竞技名场面');
    }
  }
  if (match[1] === '1') {
    // v1 did not record whether the original event was unique.
    return found === requested
      ? { index: found, notice: '旧链接无法确认原事件是否唯一，已按原步骤定位。' }
      : atRound(first, '旧链接的步骤已变化，无法确认原事件');
  }
  return {
    index: found, notice: found === requested ? '' : '回放步骤编号已变化，已重新定位到分享的事件。',
  };
}
