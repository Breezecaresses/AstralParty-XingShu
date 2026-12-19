import type { ReplayAnalysisReport, ReplayMissionItem, ReplayPlayerReport, ReplayStep } from './webCloudClient.ts';

type RosterSource = {
  players: readonly Pick<ReplayPlayerReport, 'id'>[];
  meta?: { rounds: number };
  steps?: readonly { round?: number; players: readonly { pid: string }[] }[];
  roundTrends?: readonly { round: number; players: object }[];
  roundEconomy?: readonly { round: number; players: object }[];
};
type MissionSource = {
  meta: { rounds: number };
  missions?: readonly ReplayMissionItem[];
  steps?: readonly Pick<ReplayStep, 'round' | 'kind' | 'title'>[];
};

// Only cache the new object returned by checkReplayReport. Raw inputs, including
// copies with a different roster, must be evaluated using their own evidence.
const indexed = new WeakMap<object, { roster: boolean; missions: ReplayMissionItem[] }>();

export function indexReplayEvidence<T extends ReplayAnalysisReport>(report: T, source: ReplayAnalysisReport): T {
  // Inspect the original frames before duplicate snapshots are discarded.
  indexed.set(report, { roster: hasCompleteRoster(source), missions: replayMissions(report) });
  return report;
}

/** Sparse frames and smaller parties are valid. A different player in a player-only
 * table is evidence that the settlement is partial. Actors, payees and mission
 * targets can be NPCs or anonymous and do not establish another seat. */
export function hasCompleteRoster(report: RosterSource): boolean {
  const cached = indexed.get(report);
  if (cached) return cached.roster;
  const seats = new Set(report.players.map(p => p.id));
  if (!seats.size || seats.size !== report.players.length || report.players.some(p => !p.id?.trim())) return false;
  for (const step of report.steps ?? []) {
    // Preserve the original offsets, but a frame outside this match cannot
    // establish the presence of a missing player.
    if (report.meta && step.round != null && (step.round < 0 || step.round > report.meta.rounds)) continue;
    for (const p of step.players) if (!seats.has(p.pid)) return false;
  }
  for (const rows of [report.roundTrends, report.roundEconomy]) {
    for (const row of rows ?? []) {
      if (report.meta && row.round > report.meta.rounds) continue;
      for (const pid of Object.keys(row.players)) if (!seats.has(pid)) return false;
    }
  }
  return true;
}

/** Keep unique labels. Older reports use both zero-based and one-based slots.
 * If the seat number is ambiguous, give the player a stable, anonymous alias. */
export function normalizeReplaySeats(players: readonly ReplayPlayerReport[]): ReplayPlayerReport[] {
  const labels = new Map<string, number>();
  const slots = new Map<number, number>();
  for (const p of players) {
    const key = p.label.trim().toUpperCase();
    labels.set(key, (labels.get(key) ?? 0) + 1);
    slots.set(p.slot, (slots.get(p.slot) ?? 0) + 1);
  }
  const offset = slots.has(0) ? 1 : 0;
  const aliases = new Map<string, string>();
  let next = 1;
  for (const p of [...players].sort((a, b) => a.id < b.id ? -1 : a.id > b.id ? 1 : 0)) {
    const label = p.label.trim();
    if (label && labels.get(label.toUpperCase()) === 1) continue;
    const slot = p.slot + offset;
    let alias = 'P' + slot;
    if (slot < 1 || slot > 64 || slots.get(p.slot) !== 1 || labels.get(alias) === 1) {
      do { alias = '角色' + next++; } while (labels.has(alias));
    }
    aliases.set(p.id, alias);
  }
  return players.map(p => {
    const label = aliases.get(p.id) ?? p.label.trim();
    return label === p.label ? p : { ...p, label };
  });
}

export function validMissionCompletion(m: ReplayMissionItem, rounds: number) {
  return m.completedRound != null && Number.isSafeInteger(m.completedRound) && m.completedRound > 0 &&
    m.completedRound <= Math.min(rounds, 10_000) && (m.appearedRound == null ||
      (Number.isSafeInteger(m.appearedRound) && m.appearedRound >= 0 && m.appearedRound <= m.completedRound));
}

const shortProgress = (m: ReplayMissionItem) => Number.isFinite(m.progress) && Number.isFinite(m.total) &&
  m.total > 0 && m.progress < m.total;

// Repeated rows are snapshots, not additional damage. Keep evidence of
// unfinished progress and suppress contradictory contributions.
function mergeMission(a: ReplayMissionItem, b: ReplayMissionItem): ReplayMissionItem {
  const damage = new Map(Object.entries(a.damageByPlayer ?? {}));
  for (const [pid, value] of Object.entries(b.damageByPlayer ?? {})) {
    if (!damage.has(pid)) damage.set(pid, value);
    else if (damage.get(pid) !== value) damage.set(pid, null);
  }
  const row = shortProgress(b) && (!shortProgress(a) || b.progress < a.progress) ? b : a;
  return { ...row, isMonsterMission: a.isMonsterMission && b.isMonsterMission, damageByPlayer: Object.fromEntries(damage) };
}

// A completion round is an observation about an occurrence, not its identity.
// Without a reliable id and activation round only collapse identical snapshots.
// Combining two same-name anonymous tasks could invent a joint contribution.
function occurrenceKey(m: ReplayMissionItem) {
  const id = String(m.id ?? '').trim();
  const identity = [id, m.title.trim(), m.appearedRound];
  if (/^[1-9]\d*$/.test(id) && Number.isSafeInteger(Number(id)) &&
      Number.isSafeInteger(m.appearedRound) && m.appearedRound >= 0) return JSON.stringify(identity);
  const damage = Object.entries(m.damageByPlayer ?? {}).sort(([a], [b]) => a < b ? -1 : a > b ? 1 : 0);
  return JSON.stringify([...identity, m.completedRound, m.isMonsterMission, m.total, m.progress, damage]);
}

/** One entry per objective occurrence. A full counter never supplies a missing
 * completion round. Conflicting rounds or a short counter require a unique event. */
export function replayMissions(report: MissionSource): ReplayMissionItem[] {
  const cached = indexed.get(report);
  if (cached) return cached.missions;
  const occurrences = new Map<string, Map<number | null, ReplayMissionItem>>();
  for (const m of report.missions ?? []) {
    const done = validMissionCompletion(m, report.meta.rounds) ? m.completedRound : null;
    const item = done === m.completedRound ? m : { ...m, completedRound: done };
    const key = occurrenceKey(item);
    let snapshots = occurrences.get(key);
    if (!snapshots) {
      snapshots = new Map();
      occurrences.set(key, snapshots);
    }
    const previous = snapshots.get(done);
    snapshots.set(done, previous ? mergeMission(previous, item) : item);
  }
  const groups = Array.from(occurrences.values(), snapshots => [...snapshots.values()]);
  if (!groups.some(rows => rows.length > 1 || (rows[0].completedRound && shortProgress(rows[0])))) {
    return groups.map(rows => rows[0]);
  }

  const candidates = new Map<string, number>();
  const events = new Map<string, number>();
  for (const rows of groups) {
    for (const m of rows) {
      if (!m.completedRound) continue;
      const key = m.completedRound + ':' + m.title.trim();
      candidates.set(key, (candidates.get(key) ?? 0) + 1);
    }
  }
  for (const step of report.steps ?? []) {
    if (step.kind !== 'mission') continue;
    const title = /^任务完成[：:]\s*(.+)$/.exec(step.title)?.[1].trim();
    if (!title) continue;
    const key = step.round + ':' + title;
    events.set(key, (events.get(key) ?? 0) + 1);
  }
  return groups.map(rows => {
    const first = rows[0];
    if (rows.length === 1 && (!first.completedRound || !shortProgress(first))) return first;
    const matching = rows.filter(m => m.completedRound && events.has(m.completedRound + ':' + m.title.trim()));
    if (matching.length === 1) {
      const m = matching[0];
      const key = m.completedRound + ':' + m.title.trim();
      if (candidates.get(key) === 1 && events.get(key) === 1) return m;
    }
    if (rows.length === 1) return { ...first, completedRound: null };
    // Do not attribute any of the competing snapshots' damage to a team.
    const earliest = rows.reduce((a, b) => (a.completedRound ?? 0) <= (b.completedRound ?? 0) ? a : b);
    return { ...earliest, completedRound: null, damageByPlayer: {} };
  });
}
