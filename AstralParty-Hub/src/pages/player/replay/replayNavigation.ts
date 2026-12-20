import type {
  ReplayAnalysisReport, ReplayBoardNode, ReplayChipEvent, ReplayStep, ReplayTransferEvent, ReplayTransferOpportunity,
} from '../../../shared/webCloudClient.ts';
import { boardSeats } from './replayBoard.ts';
import { formatInt, heroDisplayName, validChipChoice } from './replayShared.ts';

type Event = ReplayChipEvent | ReplayTransferEvent | ReplayTransferOpportunity;
type Target = { position: number; precision: 'step' | 'round' };

export interface BoardDisplay {
  pinnedNodeId: number | null;
  showIds: boolean;
}

export type BoardAction = { type: 'tile'; id: number } | { type: 'follow' } | { type: 'toggleIds' };

// Keep a pin across ordinary playback. Explicitly following also works when a
// moment points to the current frame and no step-change effect would fire.
export function updateBoardDisplay(state: BoardDisplay, action: BoardAction): BoardDisplay {
  switch (action.type) {
    case 'tile':
      return { ...state, pinnedNodeId: state.pinnedNodeId === action.id ? null : action.id };
    case 'follow':
      return { ...state, pinnedNodeId: null };
    case 'toggleIds':
      return { ...state, showIds: !state.showIds };
  }
}

export function tileLabel(tile: Pick<ReplayBoardNode, 'id' | 'isShop' | 'isHome'>, showIds: boolean) {
  const symbol = tile.isShop ? '商' : tile.isHome ? '起' : '';
  return showIds ? symbol + tile.id : symbol;
}

export function roundStarts(steps: readonly Pick<ReplayStep, 'round'>[]) {
  const starts = new Map<number, number>();
  steps.forEach((s, position) => {
    if (!starts.has(s.round)) starts.set(s.round, position);
  });
  return starts;
}

export function replayRoundPositionLabel(step?: Pick<ReplayStep, 'kind' | 'round'>) {
  return step?.kind === 'round' || (step?.kind === 'init' && step.round === 1) ? '轮初' : '首条记录';
}

export function playbackTargets(
  starts: ReadonlyMap<number, number>, currentRound: number, position: number, length: number,
) {
  const rounds = Array.from(starts.keys());
  const i = rounds.indexOf(currentRound);
  return {
    previousRound: i > 0 ? starts.get(rounds[i - 1]) : undefined,
    nextRound: i >= 0 && i + 1 < rounds.length ? starts.get(rounds[i + 1]) : undefined,
    previousStep: position > 0 ? position - 1 : undefined,
    nextStep: position + 1 < length ? position + 1 : undefined,
    canPlay: length > 1,
  };
}

function append<T>(map: Map<string, T[]>, key: string, value: T) {
  const entries = map.get(key);
  if (entries) entries.push(value);
  else map.set(key, [value]);
}

// Only these public game actions and a positive integer amount can identify
// a transfer. Never turn arbitrary descriptions or player names into link data.
const transferSources = new Set([
  '代付', '商店代付', '远程商店代付', '卡牌商店代付', '普通商店代付', '本地商店代付',
  '角色技能转账', '转账',
]);

function isTransferSource(source?: string): boolean {
  return transferSources.has(source?.trim() ?? '');
}

const counter = (n: unknown): n is number => typeof n === 'number' && Number.isSafeInteger(n) && n >= 0;

// Equal payments by the same player in one round are legal. Only collapse
// repeated wire rows when both event identifiers and all action facts agree.
function uniqueTransfers(transfers: ReplayTransferEvent[]) {
  const seen = new Set<string>();
  return transfers.filter(t => {
    if (!counter(t.index) || !counter(t.stepIndex)) return true;
    const key = JSON.stringify([t.index, t.stepIndex, t.round, t.fromPid, t.toPid, t.source?.trim(), t.amount]);
    if (seen.has(key)) return false;
    seen.add(key);
    return true;
  });
}

// Keep raw transfer records available for export. The highlight picker and
// the "actual transfers" tab must agree on what was actually transferred.
export function recordedTransfers(report: Pick<ReplayAnalysisReport, 'transfers' | 'meta' | 'transferSummary'>) {
  const unique = uniqueTransfers(report.transfers);
  const rows = unique.filter(t => isTransferSource(t.source) &&
    t.fromPid?.trim() && t.toPid?.trim() && t.fromPid !== t.toPid &&
    Number.isSafeInteger(t.amount) && t.amount > 0 &&
    Number.isSafeInteger(t.round) && t.round > 0 && t.round <= report.meta.rounds);
  const duplicates = report.transfers.length - unique.length;
  const total = rows.reduce((sum, t) => sum + t.amount, 0);
  return {
    rows, omitted: unique.length - rows.length, count: rows.length, total: counter(total) ? total : undefined,
    ...(duplicates ? { duplicates } : {}),
  };
}

export function transferSummaryNotice(summary: { count?: number; totalGold?: number }, details: ReturnType<typeof recordedTransfers>) {
  const { count, totalGold } = summary;
  if ((count == null || count === details.count) && (totalGold == null || totalGold === details.total)) return;
  const reported = [counter(count) && count !== details.count && formatInt(count) + ' 笔',
    counter(totalGold) && totalGold !== details.total && formatInt(totalGold) + ' 星币']
    .filter(Boolean).join('、');
  if (!reported) return '原汇总数字无效，仅按明细统计。';
  return '原汇总为 ' + reported + (details.count ? '，与明细不一致，仅按明细统计。' : '，未找到可核实的明细。');
}

// Optional names on event rows can be stale. Use the same identity and
// temporary labels as the board, including for shop opportunities.
export function transferParticipants(report: Pick<ReplayAnalysisReport, 'players' | 'steps'>) {
  const seats = boardSeats(report);
  return new Map(Array.from(seats, ([pid, { label, color, player }]) => [pid, {
    color, name: label + ' ' + (player ? heroDisplayName(player) : '未列入结算'),
  }] as const));
}

export function transferStepDetails(step: ReplayStep) {
  const source = step.detail?.trim();
  if (step.kind !== 'transfer' || !step.actorPid || !step.targetPid ||
    step.actorPid === step.targetPid || !isTransferSource(source)) return;
  const amount = Number(/(?:^|[\s:：])([1-9]\d*)\s*星币\s*$/.exec(step.title)?.[1]);
  if (Number.isSafeInteger(amount)) return { source, amount };
}

// The parser may point at each transfer or at the preceding frame, by
// array position or by frame ID. Mixing conventions within one group can
// attach the second of consecutive payments to the first payment.
function locateTransfers(events: ReplayTransferEvent[], candidates: number[], steps: ReplayStep[], targets: Map<Event, Target>) {
  if (!candidates.length || events.length > candidates.length) return;
  if (candidates.length === 1) {
    targets.set(events[0], { position: candidates[0], precision: 'step' });
    return;
  }
  if (events.some(e => !counter(e.stepIndex)) || new Set(events.map(e => e.stepIndex)).size !== events.length) return;
  const matches: (number | null)[][] = [];
  for (const offset of [0, 1]) {
    for (const byId of [false, true]) {
      const hints = new Map<number, number | null>();
      for (const i of candidates) {
        const frame = steps[i - offset];
        if (!frame || frame.round !== steps[i].round) continue;
        // A partial group cannot establish that an unrelated action was
        // the intended predecessor. A complete group can prove the offset.
        if (offset && events.length < candidates.length &&
            (frame.actorPid !== steps[i].actorPid || !['move', 'transfer'].includes(frame.kind))) continue;
        const hint = byId ? frame.index : i - offset;
        hints.set(hint, hints.has(hint) ? null : i);
      }
      const positions = events.map(e => hints.get(e.stepIndex));
      // A repeated frame ID is ambiguous, not evidence against that
      // convention. In a partial group it must veto a conflicting offset.
      if (positions.every((p): p is number | null => p !== undefined)) matches.push(positions);
    }
  }
  if (!matches.length) return;
  events.forEach((event, i) => {
    const position = matches[0][i];
    if (position != null && matches.every(m => m[i] === position)) targets.set(event, { position, precision: 'step' });
  });
}

export function stepChipName(step: ReplayStep) {
  return /选择筹码「([^」]+)」/.exec(step.title)?.[1].trim();
}

function actorDetails(step: ReplayStep) {
  const snapshot = step.players?.find(p => p.pid === step.actorPid);
  const tile = /当前第\s*(\d+)\s*格/.exec(step.detail);
  const coins = /星币\s*[：:]?\s*(\d+)(?![.\d])/.exec(step.detail);
  const fromNode = tile ? Number(tile[1]) : snapshot?.node;
  const gold = coins ? Number(coins[1]) : snapshot?.gold;
  if ((fromNode != null && !counter(fromNode)) || (gold != null && !counter(gold)) ||
      (snapshot && (snapshot.node !== fromNode || snapshot.gold !== gold))) return;
  return { fromNode, gold };
}

export function rollStepDetails(step: ReplayStep) {
  if (step.kind !== 'roll' || !step.actorPid) return;
  const roll = Number(/掷出\s*(\d+)\s*点/.exec(step.title)?.[1]);
  const details = actorDetails(step);
  if (counter(roll) && details?.fromNode != null) return { ...details, roll, fromNode: details.fromNode };
}

// Opportunity order is not action order. Partition by round and actor first,
// then require a unique match on the available evidence in both directions.
function locateOpportunities(
  events: ReplayTransferOpportunity[], candidates: number[], steps: ReplayStep[], targets: Map<Event, Target>,
) {
  const remote = events[0].isRemote;
  const frames = [];
  for (const index of candidates) {
    const step = steps[index];
    if (remote && !/远程商店/.test(step.title + ' ' + step.detail)) continue;
    const details = remote ? actorDetails(step) : rollStepDetails(step);
    if (!details) return; // A missing roll could be any one of this actor's opportunities.
    frames.push({ ...details, index });
  }
  if (!frames.length) return;
  // Remote shops may omit the origin or the balance. Omit a missing dimension
  // from the index, but never accept contradictory evidence for an actual pair.
  const useNode = !remote || (frames.every(f => f.fromNode != null) && events.every(e => counter(e.fromNode)));
  const useGold = frames.every(f => f.gold != null) && events.every(e => counter(e.gold));
  const key = (v: { roll?: number; fromNode?: number; gold?: number }) =>
    JSON.stringify([!remote && v.roll, useNode && v.fromNode, useGold && v.gold]);
  const byEvidence = new Map<string, typeof frames[number] | null>();
  const claimed = new Set<string>();
  for (const frame of frames) {
    const k = key(frame);
    byEvidence.set(k, byEvidence.has(k) ? null : frame);
  }
  for (const e of events) {
    const k = key(e);
    if (claimed.has(k)) byEvidence.set(k, null);
    claimed.add(k);
  }
  for (const event of events) {
    const frame = byEvidence.get(key(event));
    if (!frame || !event.pid || (frame.fromNode != null && event.fromNode != null && event.fromNode !== frame.fromNode) ||
        (frame.gold != null && event.gold != null && event.gold !== frame.gold)) continue;
    targets.set(event, { position: frame.index, precision: 'step' });
  }
}

// Resolve against the whole report before any UI filter. A wire stepIndex can point
// at the move preceding payment, and step.index need not be an array position.
export function replayEventTargets(
  report: Pick<ReplayAnalysisReport, 'steps' | 'chipEvents' | 'transfers' | 'transferSummary'> &
    { meta?: Pick<ReplayAnalysisReport['meta'], 'rounds'> },
) {
  const { steps } = report;
  const starts = roundStarts(steps);
  const targets = new Map<Event, Target>();
  const groups = new Map<string, Event[]>();
  const positions = new Map<string, number[]>();
  const key = (kind: string, round: number, actor: string, target = '', source?: string, amount?: number) =>
    JSON.stringify([kind, round, actor, target, source, amount]);

  for (const e of report.chipEvents) append(groups, key('chip', e.round, e.pid), e);
  for (const e of uniqueTransfers(report.transfers)) {
    append(groups, key('transfer', e.round, e.fromPid, e.toPid, e.source?.trim(), e.amount), e);
  }
  for (const e of report.transferSummary.opportunities || []) {
    append(groups, key(e.isRemote ? 'shop' : 'roll', e.round, e.pid), e);
  }
  steps.forEach((s, position) => {
    if (!['chip', 'transfer', 'roll', 'shop'].includes(s.kind)) return;
    const transfer = s.kind === 'transfer' ? transferStepDetails(s) : undefined;
    if (s.kind === 'transfer' && !transfer) return;
    const k = key(s.kind, s.round, s.actorPid, transfer ? s.targetPid : '', transfer?.source, transfer?.amount);
    if (groups.has(k)) append(positions, k, position);
  });

  for (const [k, events] of groups) {
    if (report.meta && events[0].round > report.meta.rounds &&
        !(report.meta.rounds === 0 && 'chosen' in events[0] && starts.has(events[0].round))) continue;
    const candidates = positions.get(k) || [];
    const start = starts.get(events[0].round);
    if (start != null) for (const event of events) targets.set(event, { position: start, precision: 'round' });
    const opportunities = events.filter((e): e is ReplayTransferOpportunity => 'reachableShops' in e);
    if (opportunities.length) {
      locateOpportunities(opportunities, candidates, steps, targets);
      continue;
    }
    if (events.every((e): e is ReplayTransferEvent => 'fromPid' in e)) {
      locateTransfers(events, candidates, steps, targets);
      continue;
    }
    // order can span multiple rounds. Sort within this group without modifying the report.
    const choices = new Map<string, number | null>();
    if ('chosen' in events[0]) {
      const order = (e: Event) => 'chosen' in e ? e.order ?? 0 : 0;
      events.sort((a, b) => order(a) - order(b));
      if (events.length === candidates.length && new Set(events.map(order)).size === events.length &&
          events.every((e, i) => 'chosen' in e && validChipChoice(e) && e.chosen.name.trim() === stepChipName(steps[candidates[i]]))) {
        events.forEach((e, i) => targets.set(e, { position: candidates[i], precision: 'step' }));
        continue;
      }
      for (const position of candidates) {
        const name = stepChipName(steps[position]);
        if (name) choices.set(name, choices.has(name) ? null : position);
      }
    }

    // Incomplete or reordered groups require an unambiguous one-to-one match.
    const unique = new Map<number, Event | null>();
    for (const event of events) {
      const position = 'chosen' in event ? choices.get(event.chosen.name.trim()) : undefined;
      if (position != null) unique.set(position, unique.has(position) ? null : event);
    }
    for (const [position, event] of unique) {
      if (event && 'chosen' in event && validChipChoice(event)) targets.set(event, { position, precision: 'step' });
    }
  }
  return targets;
}
